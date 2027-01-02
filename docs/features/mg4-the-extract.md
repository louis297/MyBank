---
title: "MG4: The extract"
status: accepted
language: en
created: 2026-12-30
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/mg-migration.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0010-what-a-migration-brings-into-the-new-core.md
  - docs/features/sk1-solution-and-reference-checks.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/sk4-code-checks-of-the-architecture-test.md
  - docs/features/lg1-fineract-running-locally.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg3-the-generator.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/lg5-control-reports.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg9-transform-and-package.md
  - docs/guides/build-and-test.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
  - docs/features/mg7-the-mock-run-by-one-command.md
---

# MG4: The extract

The third item of the [MG roadmap](../roadmaps/mg-migration.md), and the first that reads the legacy bank for a migration. It stands on [ADR 0001](../adr/0001-modules-and-hosts.md) points 5, 9, 27 and 48 for the migration tool and its extract part, on [ADR 0010](../adr/0010-what-a-migration-brings-into-the-new-core.md) points 1, 4, 31 and 35 for what a migration brings and as at which date, on [LG4](lg4-advancing-the-business-date.md) for the advance and for what "closed" means, on [LG5](lg5-control-reports.md) for a quiet Fineract and for the reads of a whole bank, on [LG6](lg6-verifying-fineracts-behaviour.md) for what Fineract does, on [MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) for the bank that is read, and on [CH9](ch9-the-fineract-adapter-reading.md) for the Fineract stand-in and for the check that keeps Fineract's name in its place.

## Summary

Until now nothing reads the legacy bank whole but the control report, which gives counts and sums. MG4 builds the first part of the migration tool: a command that reads everything a migration needs from Fineract, record by record, as at the business date that Fineract closed last, and writes it into files. Every later item on the legacy side of a package reads those files, and none of them reads Fineract.

It adds:

- two projects: `Migration`, the migration tool, a command with verbs; and `Migration.Extract`, its extract part, which is the one place in the migration tool that may know Fineract;
- the check that keeps Fineract's name in two projects, `Backends.Fineract` and `Migration.Extract`, and out of `Migration`;
- the verb `extract <folder>`, which reads Fineract through its API, sends nothing but `GET` requests, and writes **an extract**: seven data files and a manifest;
- what an extract holds: customers with their identifiers, accounts with their products and states, balances, amounts on hold, interest earned and not yet posted, every transaction of every account, the balance of each GL account, and the products and the tax of the reference data;
- a refusal of a Fineract that is not quiet, and of one whose interest is not as at the date of the extract;
- in the legacy tooling, one word for `advance`, `calculate-interest`, by which the advance of a business date makes Fineract work out every active account's interest as at that date. `rebuild` asks for it in its last advance, so that every baseline can be extracted;
- three rules of LG6, R84 to R86, for what Fineract was seen to do while this spec was written;
- what the Fineract stand-in learns, the canned responses that the extract's tests need, and legacy-bank checks of the extract;
- a guide to the migration tool.

It changes no project under `src/` that exists, no route, no wire shape of the outward contract, and nothing under `database/`. The migration tool connects to no database yet.

It makes the choices the roadmap left to it (MG roadmap, section 7).

| Row | Choice | Rule |
|---|---|---|
| 13 | The extract reads Fineract through its API, by a client of its own. It shares no code with the Fineract adapter: `Migration.Extract` references no project. | R2, R7 |
| 13 | **The extract only reads.** The roadmap suggested that the migration tool asks Fineract to work out each account's interest before it extracts. Two things that were seen stand against that. Fineract's figure counts the business date on which it is asked (LG6 R21), so a figure as at the close of `D` can only be had while `D` is still open, which is before the advance of `D` ends and before any extract may be made. And the request puts right a balance that `corrupt` wrote (LG6 R83), so it has to come before `corrupt`, which `rebuild` calls last. So the work is the legacy bank's own end-of-day work: the advance does it, when it is asked to, as its last work before the job and the move. | R8, R12, R13 |
| 13 | The extract does not trust that this was done. It reads the date beside each active account's figure, and is refused when one is not `D`. | R14 |
| 5 | The extract part is the project `Migration.Extract`, as decided when MG opened. The check of CH9 R6 gets it as the second place where Fineract's name may stand, and gets `Migration` as one more project in which it may not. | R1 to R3 |
| 14 | The files of an extract are text, one record on a line, each line a JSON object. They hold no id of Fineract's, no time and no address, so the same legacy bank gives the same bytes. The folder of an extract is the archive of ADR 0010 point 4: it is kept whole, beside the package that is made from it, and nothing writes to it once its manifest is there. | R24 to R28 |
| Item MG4 | The balance of a GL account is read from the running balances of Fineract's journal, and not from Fineract's report `Trial Balance Table`, which is the control report's path (MG roadmap, principle 1). The control report's check `running-balances` shows on the legacy side that the two agree. | R20 |
| Item MG4 | A hold that is in place is found among the transactions: Fineract marks a hold that was released, and the extract passes the mark on. | R19 |

MG4 leaves these to later items:

- reading the files of an extract: the data profile, with what it finds in the migration bank, which [MG2](mg2-data-profiling-and-the-mapping-spec.md) built with the one reader of an extract (MG2 R2 and R5), and the transform (MG9). This spec fixes the files, and says what a reader checks first (R25);
- what becomes of each field in the new core, of an account in a state that the new core does not have, and of a figure of interest that is as at an account's closing date: the mapping spec and the cleansing rules, which MG2 wrote (MG2 R20 to R38). The extract takes what Fineract holds and changes nothing;
- the package, the control file, which figures of the control report a batch takes, and how a package names the extract it was made from (MG9; MG roadmap, section 7, rows 23 and 24). The extract counts nothing for the control file (R29);
- where a mock run puts its extract, and what it deletes before the next. [MG7](mg7-the-mock-run-by-one-command.md) has built it: an extract lies in the folder of its mock run, and nothing is deleted, because each run has a folder of its own (MG7 R7). How step 8 of the closing demo takes an account out of an extract is MG7's guide to say: a hand that changes a data file changes its line of the manifest too (R25);
- the second extract of a parallel run, as at its last date. [MG8](mg8-the-parallel-run.md) has built it: the verb `extend` makes the last advance of the run with `calculate-interest`, as R12 says, and the verb `figures` adds up what the legacy bank did from the second extract (MG8 R12, R14 and R15);
- an extract on the VPS's side of a migration, and how long its archive is kept there (CO3, CO5);
- an extract of another legacy core, or of a bank that keeps more of a customer than the legacy bank does (CX4).

## Rules

The words of LG1 to LG6 and of MG6 hold here for what is said of Fineract and of the legacy tooling: the tooling, an answer, a refusal, a failure, an error code, an entry, an advance, closed, the control report, a check, a behaviour check, the default bank, the migration bank, a baseline. Words added below.

- **The migration tool** is the command of R5. **The extract part** is the project `Migration.Extract` (R2).
- **The legacy side** of a package is everything of a migration that comes before a package exists: the extract, the data profile, the transform and the writing of the package. It may know Fineract. The load and the migration reconciliation are on the other side, and may not.
- **An extract** is the folder that the verb `extract` writes: seven data files and a manifest (R24, R25). To extract is to make one.
- `D` stands for the date an extract is as at: the latest business date that Fineract has closed (R9). **The open date** is the day after `D`.
- Fineract is **quiet** when nothing in it is dated after `D` and nothing was booked or undone after `D` was closed (R10). This is LG5's word, and here it asks two things more than LG5 R4 does.
- A **record** is one line of a data file. Its **key** is what names it: a customer number, an account number, a `glCode`, a short name.
- A **figure of interest** is what Fineract gives as an account's `summary.interestNotPosted`: the interest that the account has earned and that was not yet posted.
- A member of Fineract's JSON is named as Fineract names it.

### The projects, and where Fineract's name may stand

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The project `Migration`** is `src/Migration/MyBank.Migration.csproj`, an executable: the migration tool. In MG4 it references `Migration.Extract` and no other project. It holds the command of R5 and nothing of an extract, and no later verb of the legacy side changed anything in it (MG2 R1; MG9 R1; [MG8](mg8-the-parallel-run.md) R15): it reads the verb, and hands the rest of the arguments, the environment variables, the two outputs and a `TimeProvider` to the part that offers the verb. A verb of the legacy side gets a function that reads a variable by its name, and since [MG5](mg5-load-and-the-migration-reconciliation.md) a verb of the bank's side gets them all, so that it can refuse one that is misspelled (MG5 R3). Since [MG5](mg5-load-and-the-migration-reconciliation.md) (R1) it also references `Primitives`, `Platform`, `Core.Ledger`, `Core.Products`, `Core.Accounts`, `Core.Interest` and `SchemaApplicator`, for the verbs of the bank's side, which read a package and call the core. Since [MG8](mg8-the-parallel-run.md) (R16) it reads the plans of a parallel run too, by a reader of its own. It declares no package. The ASP.NET Core framework comes with the core projects, and the command serves nothing with it. It is no host: it has no health check, no telemetry and no route, and it does not reference `ServiceDefaults`. It connects to no database in MG4, so it makes no start-up check yet: the first verb that connects makes it (MG5; ADR 0002 point 21). The table of ADR 0001 point 5 allows `Migration` every project above the hosts, and each later item adds the references that it needs. Its test project is `tests/Migration.Tests`. | ADR 0001 points 5, 10 and 27; MG roadmap, section 7, row 5 | Architecture test (SK1 R2 and R7); tests |
| R2 | **The project `Migration.Extract`** is `src/Migration.Extract/MyBank.Migration.Extract.csproj`, a library: the extract part of the migration tool. It is where the legacy side of a package is built: in MG4 the extract, and after it the data profile (MG2), the transform and the writing of a package (MG9). The table of ADR 0001 point 5 gets a row for it, below the row of `Migration`: it may reference `Primitives`, and nothing else. It references no project: it reads Fineract's amounts as text and writes them as text (R23), and needs no type of `Primitives` for that. The data profile and the transform read the amounts of an extract as decimals, by a small type of its own (MG2 R2). It references no `Core.*` project, so nothing on the legacy side can call the new core, and it does not reference `Backends.Fineract`: what the two would share is a hundred lines that send a `GET`, and a reference would hand the extract the adapter's port. It declares no package: the base class library has the HTTP client, the JSON reader and writer, and SHA-256. Only `Migration` references it. It has one public type, which offers its verbs to the command. Its test project is `tests/Migration.Extract.Tests`. `MyBank.slnx` lists the four new projects (SK1 R1). This amends ADR 0001 points 5, 9 and 10, and settles what its "What is left open" left to this roadmap. | ADR 0001 points 5, 6, 9 and 10, and "What is left open"; MG roadmap, section 7, row 5 and principle 3 | Architecture test (SK1 R2, R7 and R8); review |
| R3 | **Fineract's name stands in two projects.** The check of CH9 R6 changes in two things. `Migration.Extract` is a second project that it does not look into: there a literal may hold `fineract` and a type may have it in its full name, as in `Backends.Fineract`. And `Migration` is one more project that it does look into, beside the projects above the hosts: the command names no setting, no route and no type of Fineract's. So the names of the settings of R6 are literals of `Migration.Extract`. The failure still names ADR 0001 point 9. The check of the operating system's clock (SK4 R5) gets `Migration.Extract` as one more project that it covers: the extract part is handed a `TimeProvider` and makes none. `Migration` stays among the projects that the clock check leaves out, as a host does. The other code checks of SK4 cover every project, and so both. This changes CH9 R6 and SK4 R5. | ADR 0001 point 9 and "What is left open"; CH9 R6; SK4 R5; MG roadmap, section 7, row 5 | Architecture test |
| R4 | **What the extract part does not know.** It knows nothing of the new core: no type, no table and no word of `Core.*` is in it, and what it writes in MG4 is in Fineract's words (R22). It knows nothing of the legacy tooling: it reads no file of `legacy/`, no plan, no input word and no dirty data list (MG6 R31), and shares no code with `Tooling` (ADR 0001 point 48). `extract`, `profile` and `figures` read no control report. The verb `package` is given one as a file, and reads it by a reader of its own, written from the form of LG5 R18 ([MG9](mg9-transform-and-package.md) R18 to R21). It is not told which bank Fineract holds, and extracts whatever bank is there. It knows nothing of the generator's reference data either: it takes the chart, the products and the tax from what Fineract answers (R20, R21), and refuses no bank for having another chart than LG2's. | ADR 0001 points 7, 9 and 48; MG roadmap, principles 1 and 3; LG5 R2, as the pattern | Architecture test (SK1 R7 and R9); review |

### The command

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **The command** is run as `dotnet run --project src/Migration -- <verb>`. It has four verbs of the legacy side: `extract <folder>`; since MG2 `profile <extract> <file>`; since MG9 `package <extract> <control report> <batch number> <package>`; and since MG8 `figures <extract> <since> <file>`. The last three ask nothing of Fineract and have no setting (MG2 R1; MG9 R1; [MG8](mg8-the-parallel-run.md) R15). Since [MG5](mg5-load-and-the-migration-reconciliation.md) (R2) it has two more, of the bank's side: `load <package>` and `reconcile <package> <file>`; and since MG8 two more: `forward <package> <plans>` and `compare <package> <plans> <legacy figures> <file>` (MG8 R16 and R23). It exits with `0` when the verb was carried out, with `1` when it was refused or failed, and with `2` when the arguments or the settings are wrong, in which case it asked nothing of Fineract and wrote no file. The verbs of the bank's side also exit with `3`: the verb was carried out, and what it found does not agree (MG5 R20 and R25; MG8 R22 and R23). No verb, a verb it does not have, an argument that is missing, one that is empty and one too many are wrong arguments: it then writes the verbs it has to standard error. On standard output it writes one line for each thing it did. On standard error it writes why it stopped. It reads no configuration file. | ADR 0001 point 27; SK2 R6 and LG1 R19, as the pattern | Tests |
| R6 | **The settings of `extract`** are four environment variables, with the names and the forms that the hosts have for the same four (CH9 R2): `Fineract__BaseUrl`, `Fineract__Tenant`, `Fineract__User` and `Fineract__Password`. The base address is that of Fineract's API, such as `http://127.0.0.1:14480/fineract-provider/api/v1`. A variable that is missing, or holds a value outside its form, is a problem that names the variable and never holds the password. The verb reports every problem and exits with `2`. The password may be in the environment and in the `Authorization` header of a request, and nowhere else: not in an argument, a file of an extract, a line of either output or the message of an exception (CH9 R3). The base address is no secret, and it is in no file of an extract either (R26). | CH9 R2 and R3; LG1 R14; ADR 0001 point 43 | Tests |
| R7 | **A request, and its answer.** `Migration.Extract` has a client of its own. Every request is a `GET` to a path below the base address, with the header `Fineract-Platform-TenantId`, the user and the password as HTTP basic authentication, and `Accept: application/json`. One request is under way at a time. The client reads a response as LG1 R16 does: an answer; a refusal, with its status and its error codes; or a failure of the kind credential refused, unexpected or unreachable. A request that has no response within 60 seconds is unreachable, by the `TimeProvider` that the client was given. The client sends a request once. A refusal or a failure of any request stops the extract: it exits with `1`, names the method and the path, the kind or the error codes, and writes no file. An extract only reads, so the way on is the same command again. Neither output holds a body that Fineract sent. | LG1 R15 to R18, as the pattern; LG6 R9; CH9 R7 and R8 | Tests |

### As at `D`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R8 | **The extract reads, and never writes.** Every request that the verb sends is a `GET`. After any number of extracts Fineract holds what it held: no transaction, no figure and no date of it has changed. So an extract leaves the impossible states that `corrupt` wrote (MG6 R29), and a baseline that was extracted is still the baseline. In particular the extract does not send `calculateInterest`. What Fineract has to have worked out before an extract is made is R12's, and is the legacy bank's own work. | MG roadmap, section 7, row 13 and principle 10; MG6 R29; LG6 R83 | Tests |
| R9 | **As at `D`.** The extract reads `GET /businessdate`. `D` is the date of the entry `COB_DATE` (LG4 R15). The extract is refused when Fineract has no business date, when the answer has no `COB_DATE`, and when the business date is not the day after `D`: the legacy tooling moves the date one day at a time (LG4 R13), and a Fineract in which the two dates stand otherwise was moved by something else. The verb takes no date, and an extract is never made as at another date. Every figure of an extract is as at the close of `D` (ADR 0010 point 1). | ADR 0010 point 1; LG4 R13 and R15; LG5 R3 | Tests |
| R10 | **A quiet Fineract.** What Fineract says of an account it says as it stands now (LG5 R4). So an extract is as at `D` only when nothing has happened since `D` was closed. The extract looks for six things: a journal entry dated after `D`; a customer whose `timeline` holds a date after `D`; an account whose `timeline` holds a date after `D`; a transaction whose `date` is after `D`; a transaction whose `submittedOnDate` is after `D`; and a journal entry that is dated `D` or earlier and was made after `D`. The first four are LG5 R4's. The fifth is the extract's own: a transaction that was booked on the open date and dated `D` or earlier has moved a balance after the close of `D`, and the control report counts it on its date (LG5 R4), where a migration must not bring it as a balance at the close of `D`. **The sixth finds an undo**, and was added on 2027-01-02. An undo on the open date moves a balance too, and nothing of the transaction or of its account says when it was made (LG6 R33). The journal does: an undo adds entries with the date of the transaction, whose `submittedOnDate` is the business date of the undoing (LG6 R34 and R62). The extract reads one entry, the one with the highest id (R11). The ids of the journal rise as the entries are made, and the business date never goes back, so when any entry was made after `D`, that one was. When it finds any of the six, the extract is refused. The refusal names everything that was found, each by its customer number, its account number or its date, and says that an extract is made after an advance and before anything is booked on the open date. | MG roadmap, item MG4: "A consistent snapshot"; LG5 R4; ADR 0010 point 1; LG6 R11 | Tests |
| R11 | **Reads that do not agree.** Fineract's API offers no picture of a whole bank, and an extract takes minutes. Three things show a write that landed while Fineract was read. A list whose total changes from one page to the next, or that brings an entry twice (LG5 R6). An account that names a customer or a product that the lists did not give. And the first two reads, sent again as the last two: the business date, and the number of journal entries that Fineract holds, by `totalFilteredRecords` of a read with no filter. That read asks for one entry, the one with the highest id, which is R10's. When any of the three is found, the extract fails: it says that Fineract was written to while it was read, exits with `1` and writes no file. | LG5 R6 and "What these rules do not see"; LG6 R64 | Tests |

### Interest as at `D`

R12 and R13 are legacy tooling, under `legacy/`, and change LG4. R14 is the extract's.

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R12 | **An advance can work out every account's interest.** `advance <business date>` takes one word after the date, `calculate-interest`. With it, the advance of `D` does one thing more, after the interest that is due (LG4 R10) and before the job (LG4 R11): for each savings account that is active (`status.id` 300), in the order of the list of LG4 R10, it sends `POST /savingsaccounts/{id}?command=calculateInterest`, with no body. Fineract then holds that account's figure of interest as at its business date, which is `D`, with `D` counted and no day after it (LG6 R21 and R48). The request adds no transaction and no journal entry, and changes no balance. The tooling works out no interest (LG3 R11). The work comes before the move, because a figure that is asked for on the open date counts the open date too. The advance writes one line more, with the number of accounts it asked. A refusal or a failure stops the advance as LG4 R14 says, and the way on is the same advance again: a second `calculateInterest` on one business date changes nothing (LG6 R84). When `D` was advanced already (LG4 R8), the advance sends nothing, as before, and its line says that the interest was not worked out by this run. Without the word an advance is what it was. The word is no input word (MG6 R3): it names no bank. Any other word after the date is a wrong argument. This changes LG4 R7, R14 and R16, and LG1 R19. | MG roadmap, section 7, row 13, and "Left to MG4"; LG5 R13 and "What these rules do not see"; LG6 R21, R48 and R83 | Tests; live checks |
| R13 | **`rebuild` asks for it once.** The advance of the last business date of the stretch is made with `calculate-interest`, for every input. It comes before `corrupt`, which stays the last write to a bank with dirty data (MG6 R29 and R32). So in every baseline the figure of interest of each active account is as at the bank's last business date, and a baseline can be extracted. The advances before the last are made without the word: to ask in each would add to a rebuild what the interest of a first day of a month costs, on every business date (LG5, "What these rules do not see"). Three things of a baseline change on purpose: the lines of interest in its control report, which then give one date for every active account that has earned (LG5 R13); the SHA-256 that the live check of LG5 R24 holds for the default bank; and the one that the live check of MG6 R41 holds for the migration bank. A bank that goes on after its baseline is extracted only when its last advance was asked for the interest: a hand that advances it says the word, and so does a parallel run before its second extract (MG8). This changes LG4 R18, R20 and R21, and MG6 R32, R41 and R42. | MG6 R29 and R32; LG4 R18 and R20; MG roadmap, principle 5 | Tests; live checks; by hand |
| R14 | **What the extract asks of the interest.** For each account that is active, one of two holds: its `summary.lastInterestCalculationDate` is `D`; or it has no such date and its figure of interest is zero, which is what Fineract shows of an account that never held money and of one on a product with the rate zero (LG6 R84). When an active account has neither, the extract is refused. The refusal names each such account with the date that it shows, and says that the legacy bank's interest is worked out by the advance that closes `D`, and cannot be worked out afterwards. An account in any other state is taken as Fineract shows it, with its date beside its figure (R18): a closed account shows the interest that it earned up to its closing and was never posted (LG6 R23 and R84), and what a migration does with that is MG2's. The extract works out no interest and changes no figure (ADR 0010 point 31). The figure has the decimal places of the product (LG6 R21), and it comes as it is. | ADR 0010 points 1, 27 and 31; LG5 R13; LG6 R21, R23, R48 and R84 | Tests; legacy-bank checks |
| R15 | **What LG6 gains.** Three rules are added to LG6 for this spec, in the form of LG6 R1 to R8. Their texts are in the table below. R84 gets a behaviour check on check accounts. R85 and R86 are seen by hand, in the form of LG6 R46 to R53. All were seen on 2026-12-30 ("What this spec takes from Fineract as seen"). The rules are added, and the check of R84 is run against a baseline, in the first step of the build, before any code of this spec relies on them. If the check sees anything else than its rule says, the rule and the rules of this spec that cite it are corrected in the same change, and the user is told (LG6 R8). | MG roadmap, principle 10; LG roadmap, principle 8; LG6 R1 to R8; MG6 R38, as the pattern | Behaviour checks |

The rules that LG6 gains (R15). Within these texts a rule id with no spec before it is LG6's own, as it will stand there.

| Id | Rule |
|---|---|
| R84 | **`calculateInterest` where there is nothing to bring up.** `POST /savingsaccounts/{id}?command=calculateInterest` is answered with the status `200` on every account it was tried on, and adds no transaction and no journal entry on any. On an active account on a savings product that never held money, and on an active account on a corporate product that holds money, `interestNotPosted` stays zero and the account still has no `lastInterestCalculationDate`. On an account whose figure is as at the business date already, a second request leaves the figure and the date as they are. An account that is paid out and closed (R23) shows the interest that it earned up to its closing date, with that date as its `lastInterestCalculationDate`: `99-0001-0000176-000`, which showed 6.82 as at 2026-12-03, was closed on 2026-12-06 and then showed 11.26 as at 2026-12-06. `calculateInterest` on a closed account is answered and changes nothing. |
| R85 | **A figure of interest stays when the business date moves.** Seen by hand. On a default bank whose business date was 2026-12-06, after one of its accounts had been closed for R84, `calculateInterest` was sent to each of the 157 accounts that were active, one at a time, in 33 seconds. Of the 151 on a savings product, the 146 that had held money then showed 2026-12-06, where 74 had shown 2026-12-01, 11 the 2nd, 19 the 3rd, 17 the 4th and 25 the 5th. One of them showed a figure of zero as at that date: it holds 0.10. The five that never held money, and the six on a corporate product, showed no date. Then `ACC_RBAL` was run and the business date was moved to 2026-12-07. The `summary` of every account was what it was before the move: each figure was as at 2026-12-06, the date that had just been closed. *Why no check: a check does not move the business date (R6).* |
| R86 | **The running balance of a GL account, read from the GL account, is cut.** Seen by hand. `GET /glaccounts/{id}?fetchRunningBalance=true` answered `"organizationRunningBalance":2421927` for `2010-NZD` and `2420695` for `1010-NZD`, where the entries of R81 carry 2,421,927.74 and 2,420,695.73. The fraction is gone. A reader that wants the balance of a GL account takes it from a journal entry, as R81 says, or from Fineract's report. *Why no check: nothing in the repository sends this request.* |

### What is read

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R16 | **What is read**, in this order, one request at a time. `GET /businessdate` (R9). `GET /journalentries` with no filter, for the number of entries (R11) and the one that was made last (R10), and then for one entry dated after `D` (R10). `GET /glaccounts`. `GET /taxes/group`. `GET /savingsproducts`, and then `GET /savingsproducts/{id}` for each product of the list. `GET /clients`, page after page, and then, for each customer in the order of the list, its identifiers. `GET /savingsaccounts`, page after page, and then, for each account in the order of the list, the search of its transactions, page after page. For each GL account, in the order of the list, its latest journal entry, by the two reads of LG5 R15. Last, the first two reads again (R11). Lists and pages are read as LG5 R6 says. The exact requests are under "Routes and wire shapes". Fineract's ids are taken from these answers in the same run, to send the next request and to find the customer and the product of an account, and are written nowhere (R22). | MG roadmap, item MG4: "What an extract reads"; LG5 R5 and R6 | Tests |
| R17 | **Customers, and their identifiers.** Every customer that `GET /clients` lists is one record of `customers.jsonl`, whatever its state. Every identifier of every customer is one record of `identifiers.jsonl`, whatever its type and whatever its text: a tax number that fails its check, one that is spelled with hyphens and one that is a text come as they are (MG6 R19). A customer with no identifier has no record there. The members are in the tables below. | MG roadmap, item MG4; MG6 R6 and R19 | Tests |
| R18 | **Accounts.** Every savings account that `GET /savingsaccounts` lists is one record of `accounts.jsonl`, whatever its state: an account that is closed, one that is blocked and one that was never approved among them. A record names its customer by the customer number and its product by the short name. It holds the account's state and its block, the dates of its `timeline`, its own interest rate, which is not always its product's (LG6 R74), its balance and its available balance, its amount on hold, its figure of interest with the date beside it, the date of its last deposit or withdrawal as Fineract gives it (LG6 R76), and the sums that Fineract keeps of its deposits, its withdrawals, its interest and its tax. Every amount is Fineract's own figure for the account. The extract works none out from the transactions, and does not check that the two agree: a balance that its transactions do not add up to is for the data profile to find (MG2). | MG roadmap, items MG4 and MG2; ADR 0010 points 1, 27 and 35; LG6 R74 and R76 | Tests |
| R19 | **Transactions, and holds.** Every transaction of every account is one record of `transactions.jsonl`, whatever its kind and its date, a reversed one too: the search is given no date. The legacy bank's history is brought into no posting of the new core (ADR 0010 point 2). It is extracted all the same, for three readers: the data profile, which sets each account's transactions against its balance; the mapping, which may read the date since which an account is unused from them (ADR 0010 point 35); and the archive (R28). A record names its account by the account number, and holds the transaction's own external id when it has one. A hold is a transaction of the type `onHold`. Fineract gives it a `releaseTransactionId`, which is the id of its release, or `0` while the hold is in place. The record of a hold says `released`: `true` or `false`. The record of any other transaction has `null` there. So the holds in place of an account are its records of that type that are not released, and their amounts add up to its amount on hold (LG5, as seen), which the data profile may check. | ADR 0010 points 2, 4 and 35; MG roadmap, section 7, rows 14, 18 and 21; LG6 R38 and R40 | Tests |
| R20 | **GL accounts, and their balances.** Every GL account that `GET /glaccounts` lists is one record of `gl-accounts.jsonl`. Its balance is the running balance of its latest journal entry: of the entries dated up to `D` the one that is latest by date, and among those of that date the one with the highest id, with its `organizationRunningBalance` (LG6 R81; LG5 R15). The record holds that figure and the date of that entry. A GL account with no entry has `null` for both. When the entry has `runningBalanceComputed` false, the extract is refused: the job has not run since that entry was made, so `D` was not closed by an advance. The extract does not read Fineract's report `Trial Balance Table`: that is the control report's path to the same balances (LG5 R14), and the trial balance layer of the migration reconciliation sets the one against the other (MG roadmap, principle 1 and section 7, row 25). It does not ask the GL account itself for its running balance either: that figure is cut (LG6 R86). The figure is on the side of the GL account's type, as Fineract gives it. Which side that is, and which GL account of the new core each becomes, is the mapping's (MG2). | MG roadmap, item MG4 and principle 1; ADR 0010 point 22; LG5 R14 to R16; LG6 R81 and R86 | Tests |
| R21 | **Products, and tax.** Every savings product is one record of `products.jsonl`: its short name, its currency with the decimal places, its rate, how its interest is worked out and posted, whether it withholds tax and by which tax group, its accounting rule, and the `glCode` of each GL account that its accounting names. The last comes from the read of the one product: the list does not give it. Every tax component of every tax group is one record of `taxes.jsonl`: the group, the component, its percentage, the `glCode` of the GL account that it is credited to, and the date from which it holds. This is the reference data that a mapping has to see (MG roadmap, section 7, rows 16 and 20). The extract brings no currency table, no office, no setting and no code value: an account and a product each carry their currency, and an identifier carries the name of its type. | MG roadmap, item MG4: "the reference data that the mapping needs to see"; LG2 R6 to R9 | Tests |
| R22 | **Fineract's words, and no id of Fineract's.** A file of an extract is on the legacy side: a member has the name that Fineract gives it, and a code is Fineract's whole code, such as `savingsAccountStatusType.active`. Turning them into the bank's words is the transform's (MG roadmap, principle 3). But no id that Fineract made is written: not the `id` of a customer, an account, a transaction, a product, a GL account or a journal entry, not an `accountNo`, and no id inside another member. No two builds of one legacy bank have the same ids (LG3 R5; LG2 R25), and an extract is the same for the same bank (R26). A record is named by its key: for a customer and an account the `externalId`, which in the legacy bank is the customer number and the account number (LG3 R5; LG2 R24); for a product the `shortName`; for a GL account the `glCode`. A customer, an account, a product or a GL account without its key cannot be named, and two with one key cannot be told apart: the extract is then refused, and its refusal names each by Fineract's id, on standard error and in no file. The names of Fineract's users and the times that Fineract keeps are not written either. | MG roadmap, principle 3 and "What PE taught", the last row; LG2 R24 and R25; LG3 R5 | Tests |
| R23 | **As Fineract gives it.** An amount is written as text: the digits of Fineract's JSON number, unchanged, as a JSON string, such as `"7970.950000"`, `"0"` and `"-37.500000"`. The extract reads it as text, checks that it is an optional minus sign, digits, and an optional point with digits, and never makes a binary floating point number of it. It does not round, cut or pad an amount, and it adds nothing up: a balance with a fraction of a minor unit comes with its fraction (MG6 R25). A number in another form is a failure of the kind unexpected. A date, which Fineract gives as an array of three numbers, is written `yyyy-MM-dd`, and a date that Fineract gives as text is written as that text. A member that Fineract leaves out, or gives as `null`, is `null`. A text is written as Fineract sent it, with no space taken off and no letter changed. | ADR 0004 points 16 and 17; MG roadmap, principle 6; CH9 R10; LG6 R13 and R82 | Tests |

### The files

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R24 | **The form of a data file.** An extract has seven data files, with the names of the table below. Each is text in UTF-8, with no byte order mark. Each line is one record, and ends with a line feed. A record is one JSON object, written with no space between its parts, with the members of its table in the order of its table, each of them always there. A character is escaped only where JSON asks for it: `"`, `\` and the control characters. Any other character is written as it is. The lines of a file are in the ordinal order of their text. Each record begins with its key, or with the key of what it belongs to, so the order is by customer number, by account number, by `glCode` or by short name. Two records that are the same text are two lines. A file with no record is an empty file, and is there. The form has the number `1`: a change to a file, a member or the order changes that number. | MG roadmap, item MG4: "The files of an extract" | Tests |
| R25 | **The manifest** is the file `extract.json`, written last, as one line that ends with a line feed: the number of the form, `D`, and for each data file, in the ordinal order of the names, its name, its size in bytes and its SHA-256, as 64 hexadecimal digits in lower case. Its shape is under "Routes and wire shapes". A folder with no manifest is not an extract. Whoever reads an extract checks the form, and the size and the SHA-256 of every data file, before it reads a record, and refuses an extract in which one differs. The legacy side has one reader that does it, for `profile`, for `package` (MG9 R2) and for `figures` (MG8 R15). It then holds each line to the table of its file, and the records to each other (MG2 R2). The manifest holds no count of records and no sum (R29). The SHA-256 of the manifest's own bytes names the whole extract: the verb writes it in its last line, two extracts are the same when that one figure is, and a package names its extract by it (MG9 R17). | MG roadmap, item MG4; LG1 R29 and R30, as the pattern | Tests |
| R26 | **The same bank gives the same extract.** Two extracts of one Fineract that nothing wrote to between them are the same, byte for byte, the manifest among them. So are the extracts of two baselines of one input: what differs between two builds is Fineract's ids and the times of its system clock (LG4 R20), and an extract holds neither. An extract holds no time of the machine, no name of the machine or of a user, no address of Fineract, and nothing that depends on the order in which Fineract answered. How long the verb took is written to standard output and into no file. | MG roadmap, principle 5 and closing demo, step 11; LG4 R20; LG5 R19 | Tests; legacy-bank checks; by hand |
| R27 | **The folder.** `extract <folder>` writes into a folder that it makes. The folder must not exist yet, or must be empty. It must not lie in a working tree of git: neither it nor a folder above it holds an entry named `.git`. It must not lie in the folder of an extract or of a package either (R28; MG9 R9). Otherwise the verb is refused, and exits with `1` before it asks anything of Fineract. An extract holds the name, the tax number and the balances of every customer. The legacy bank's are made up (LG3 R7), and the rule is written for a bank whose are not: on a system that has such permissions, the folder is made for its owner alone, and so is each file. An empty folder that was there, and that others could read, is from then on its owner's alone. So is that of a package (MG9 R3). The verb writes no file before it has read everything and has found nothing that R9 to R11, R14, R20 or R22 refuses. So a refusal leaves no file. A failure while the files are written leaves a folder with no manifest, which is not an extract and is deleted by hand. | LG1 R29, as the pattern; ADR 0010 point 4 | Tests |
| R28 | **The archive.** The folder of an extract is the archive that ADR 0010 point 4 speaks of: what stays readable of the legacy bank's history, outside the new core. Once the manifest is written, nothing writes to the folder: `extract` takes no folder that holds anything, and no later verb of the migration tool writes into a folder that holds a manifest. The data profile, the transform and the package each write somewhere else: `profile` refuses a file in the folder of an extract (MG2 R3), and `package` a folder in one (MG9 R3). An extract is kept whole, with the package that is made from it. A package names its extract by the SHA-256 of the manifest, which is in its control file (MG9 R17). Neither the new core nor a load reads an extract (ADR 0010 point 7). On a local machine an extract is kept for as long as whoever made it wants it: a mock run makes a new one each time, and MG7 says where it puts it. For how long the archive of the real migration is kept is CO's. An extract is kept as a backup of the legacy bank is: outside the repository, and handed to no one (LG1 R29). This fills in ADR 0010 point 4. | ADR 0010 points 4 and 7; MG roadmap, section 7, row 14; [../overview.md](../overview.md), section 4.6 | Review; tests |
| R29 | **No control total.** The extract counts nothing and adds nothing up for the control file. Its code makes no sum of balances and no count by state, and the manifest holds neither. A control total is taken from the control report, which the legacy tooling makes by another path, and the migration tool never works one out from what it extracted (MG roadmap, principle 1). The one line that the verb writes for each data file, with the number of its records, is for whoever runs it, and nothing reads it. | MG roadmap, principle 1 and item MG4: "No control total" | Review |

The data files (R24):

| File | A record is | Rule |
|---|---|---|
| `accounts.jsonl` | One savings account. | R18 |
| `customers.jsonl` | One customer. | R17 |
| `gl-accounts.jsonl` | One GL account, with its balance as at `D`. | R20 |
| `identifiers.jsonl` | One identifier of one customer. | R17 |
| `products.jsonl` | One savings product. | R21 |
| `taxes.jsonl` | One tax component of one tax group. | R21 |
| `transactions.jsonl` | One transaction of one account. | R19 |

The members of a record, in their order. "From" names the member of Fineract's answer, in the answer that R16 reads for it. Where "From" says so, the value is not Fineract's own member but what the extract found by it in the same run.

`customers.jsonl`:

| Member | From | Form |
|---|---|---|
| `externalId` | `externalId` | Text. The key. |
| `status` | `status.code` | Text. |
| `legalForm` | `legalForm.code` | Text, or `null`. |
| `firstname`, `lastname`, `fullname`, `displayName` | The members of those names. A person has the first two and an entity the third. | Text, or `null`. |
| `activationDate` | `activationDate` | Date, or `null`. |
| `submittedOnDate`, `activatedOnDate`, `closedOnDate` | The members of those names in `timeline`. | Date, or `null`. |

`identifiers.jsonl`:

| Member | From | Form |
|---|---|---|
| `client` | The `externalId` of the customer whose identifiers were read. | Text. |
| `documentType` | `documentType.name` | Text. |
| `documentKey` | `documentKey` | Text. |
| `status` | `status` | Text. |

`accounts.jsonl`:

| Member | From | Form |
|---|---|---|
| `externalId` | `externalId` | Text. The key. |
| `client` | The `externalId` of the customer whose id is `clientId`. | Text. |
| `product` | The `shortName` of the product whose id is `savingsProductId`. | Text. |
| `currency` | `currency.code` | Text. |
| `status` | `status.code` | Text. |
| `subStatus` | `subStatus.code` | Text. |
| `submittedOnDate`, `approvedOnDate`, `activatedOnDate`, `closedOnDate` | The members of those names in `timeline`. | Date, or `null`. |
| `nominalAnnualInterestRate` | `nominalAnnualInterestRate` | Amount. |
| `withHoldTax`, `allowOverdraft` | The members of those names. | `true` or `false`. |
| `taxGroup` | `taxGroup.name` | Text, or `null`. |
| `lastActiveTransactionDate` | `lastActiveTransactionDate` | Date, or `null`. |
| `savingsAmountOnHold` | `savingsAmountOnHold` | Amount, or `null`. |
| `accountBalance`, `availableBalance`, `totalDeposits`, `totalWithdrawals`, `totalInterestEarned`, `totalInterestPosted`, `totalWithholdTax`, `interestNotPosted` | The members of those names in `summary`. | Amount, or `null`. |
| `lastInterestCalculationDate`, `interestPostedTillDate` | The members of those names in `summary`. | Date, or `null`. |

`transactions.jsonl`:

| Member | From | Form |
|---|---|---|
| `account` | The `externalId` of the account whose transactions were searched. | Text. |
| `date` | `date` | Date. |
| `submittedOnDate` | `submittedOnDate` | Date. |
| `transactionType` | `transactionType.code` | Text. |
| `entryType` | `entryType` | Text, or `null`. |
| `amount` | `amount` | Amount. |
| `runningBalance` | `runningBalance` | Amount, or `null`. |
| `reversed` | `reversed` | `true` or `false`. |
| `externalId` | `externalId` | Text, or `null`. |
| `released` | For the type `savingsAccountTransactionType.onHold`: `false` when `releaseTransactionId` is `0` or is not there, and `true` otherwise. For every other type, `null`. | `true`, `false` or `null`. |

`gl-accounts.jsonl`:

| Member | From | Form |
|---|---|---|
| `glCode` | `glCode` | Text. The key. |
| `name` | `name` | Text. |
| `type` | `type.code` | Text. |
| `usage` | `usage.code` | Text. |
| `disabled`, `manualEntriesAllowed` | The members of those names. | `true` or `false`. |
| `runningBalance` | The `organizationRunningBalance` of the entry of R20. | Amount, or `null`. |
| `runningBalanceDate` | The `transactionDate` of that entry. | Date, or `null`. |

`products.jsonl`:

| Member | From | Form |
|---|---|---|
| `shortName` | `shortName` | Text. The key. |
| `name` | `name` | Text. |
| `currency` | `currency.code` | Text. |
| `decimalPlaces` | `currency.decimalPlaces` | A whole number. |
| `nominalAnnualInterestRate` | `nominalAnnualInterestRate` | Amount. |
| `interestCompoundingPeriodType`, `interestPostingPeriodType`, `interestCalculationType`, `interestCalculationDaysInYearType` | The `code` of the member of each name. | Text. |
| `withHoldTax`, `allowOverdraft`, `isDormancyTrackingActive` | The members of those names. | `true` or `false`. |
| `taxGroup` | `taxGroup.name` | Text, or `null`. |
| `accountingRule` | `accountingRule.code` | Text. |
| `accountingMappings` | One object. For each member of `accountingMappings` in the read of the one product, in the ordinal order of the names: the name, and that member's `glCode`. | An object of texts. Empty when the product has no mapping. |

`taxes.jsonl`:

| Member | From | Form |
|---|---|---|
| `group` | The `name` of the tax group. | Text. |
| `component` | `taxComponent.name` of one entry of its `taxAssociations`. | Text. |
| `percentage` | `taxComponent.percentage` | Amount. |
| `creditAccount` | `taxComponent.creditAccount.glCode` | Text, or `null`. |
| `startDate` | The `startDate` of that entry. | Date, or `null`. |

### Tests, time and documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R30 | **Canned responses, and the stand-in.** The extract is tested against the Fineract stand-in (CH9 R31), which learns the routes of R16, as the table "What the stand-in learns" under the test list says. The canned responses of the extract are files in `Migration.Extract.Tests`, each the body of one response of Fineract 1.16.1, byte for byte, with the request it answered in the file's name (CH9 R30). They are taken from a baseline, by `GET` requests alone, in the step of the build that first needs them. One is not: no bank of the legacy tooling has a closed customer, so on 2027-01-03 a customer was made and closed in the migration bank, the page that holds it was taken, and the bank was restored from its backup. It answers with the status `clientStatusType.closed` and a `timeline.closedOnDate`, as the stand-in did before. `FineractStandIn.Tests` holds the stand-in to them, for every member that the extract reads (CH9 R34). No automated test needs a Fineract, and none reads a file of `legacy/` (SK1 R9). The tests of R12 and R13 are the legacy tooling's own, in `Tooling.Tests`, against its own stand-in, with which the bank's shares nothing. | MG roadmap, principle 11 and item MG4; CH9 R30 to R35; ADR 0001 point 48 | Tests |
| R31 | **Legacy-bank checks.** `Migration.Extract.Tests` has legacy-bank checks, which run when the two variables of CH9 R36 are set and are skipped otherwise, with a reason that names the variable. They only read (CH9 R37). They are run against a baseline that was built since R13, of either bank, and hold no figure of a bank. They show that the real Fineract answers in the shapes of the canned responses, that an extract of it is made, that a second is the same, and that what the extract holds agrees with what Fineract says by reads of the check's own. CI sets neither variable. | MG roadmap, principle 11; CH9 R36 to R38 | Legacy-bank checks |
| R32 | **How long.** An extract of the default bank is expected to take about a minute, and one of the migration bank two to three: one read of identifiers for each customer, one search for each account that has up to 200 transactions, and some forty requests besides, at the 0.11 to 0.19 seconds that a request to Fineract was seen to take (LG3 R32). The last advance of a rebuild grows by the interest: by about half a minute for the default bank, from what was seen (LG6 R85), and by about a minute and a half for the migration bank. These figures are expected, not tested. They are measured by hand and written into the guide of R33 and into `legacy/README.md`. | MG roadmap, closing demo, step 4; LG4 R21; MG6 R42 | By hand |
| R33 | **Documents.** A new guide, `docs/guides/migration-tool.md`, says: what the migration tool is and how it is run; the four variables of `extract` and where the password comes from; that an extract is made of a quiet Fineract whose last advance was asked for the interest, and what each refusal means; the files of an extract, in one table; that an extract is kept outside the repository; how two extracts are compared; and how long one was seen to take. `legacy/README.md` says: the word `calculate-interest`, that `rebuild` asks for it in its last advance, what a bank that goes on has to do before it is extracted, and the new times. [../guides/build-and-test.md](../guides/build-and-test.md) names the two new test projects and the legacy-bank checks of the extract. The other documents change as the table at the end of this spec says. | MG roadmap, section 9 | Review |

What this spec takes from Fineract as seen. Everything below was seen on 2026-12-30, on the two pinned images. The legacy bank on the machine was a default bank with the business date 2026-12-06 and the close-of-business date 2026-12-05: it had 137 customers, 170 accounts and 3,062 journal entries, and its figures of interest stood at the five dates that LG5 saw. It was only read. What needed a write was done on a Fineract started for the purpose from dumps of that bank's two databases, at another port and with a volume of its own, and thrown away afterwards. Requests were sent by hand. Each observation that a rule relies on is a rule of LG6, R84 to R86 among them.

- **`calculateInterest`** (R12 to R14): as LG6 R48, R84 and R85 say. Account `99-0001-0000045-000` went from 0.80 as at 2026-12-01 to 4.78 as at 2026-12-06, with five transactions before and after, in 0.56 seconds. A request took from 0.21 to 0.56 seconds on a single account, and 0.21 on average over the 157.
- **The lists** (R17, R18). An entry of `GET /clients` has `externalId`, `status`, `legalForm`, `activationDate`, `displayName` and `timeline`, and `firstname` and `lastname` for a person or `fullname` for an entity. It has empty objects for what the legacy bank does not hold: `gender`, `clientType`, `clientClassification`. An entry of `GET /savingsaccounts` has, beside what LG5 and MG6 read of it, `clientId`, `nominalAnnualInterestRate`, `withHoldTax`, `allowOverdraft`, `taxGroup` and `summary.interestPostedTillDate`. An account that never held money has neither `totalDeposits` nor `lastInterestCalculationDate`, and an account with nothing on hold has `savingsAmountOnHold` as `null` or as zero.
- **A hold** (R19). In the search of an account's transactions, a hold that was released has the id of its release as `releaseTransactionId`, and the release has `0` there, as every other transaction has. Account `99-0001-0000002-000` had six holds and five releases: five holds named a release, and one had `0`. Its amount on hold was that one hold's amount.
- **The products and the tax** (R21). `GET /savingsproducts` gives each product without `accountingMappings`. `GET /savingsproducts/{id}` gives nine mappings, each with `id`, `name` and `glCode`. `GET /taxes/group` gives each group with its `taxAssociations`, each with its `taxComponent`, whose `percentage` is `17.500000`, and a `startDate` as text, `"2009-01-01"`.
- **The GL** (R20): as LG6 R81 and R86 say. The entry of `2010-NZD` that the two reads gave was dated 2026-12-05 and carried `"organizationRunningBalance":2421927.740000`, with `runningBalanceComputed` true. `GET /journalentries?limit=1` answered `"totalFilteredRecords":3062`.

What these rules do not see:

- **An account that was emptied on an earlier date.** When this spec was written, every account of the default bank that had held money still held some, and what Fineract shows of an active account that held money once and holds none was not seen. It was seen when the spec was built, on 2026-12-30: an active account was emptied on 2026-12-06, and the advance of 2026-12-07 was made with `calculate-interest`. The account then kept its figure, 2.46, as at 2026-12-07 (LG6 R85). So it has the date of `D` like any other, and R14 needs no third case. Neither bank that the tooling builds holds such an account.
- **The migration bank through these reads.** The shapes above were seen on a default bank. When the spec was built, the extract and the legacy-bank checks of R31 met the migration bank too, and nothing in it was refused: `calculateInterest` had brought the figure of each of its 14 blocked accounts to `D`, the two accounts that were never approved had no figure, and each closed one kept the date that it had.
- **A write that leaves no trace** (R11). A hold or a release that lands after the search of its account is not found: it adds no journal entry (LG6 R41). The account's amount on hold was read before it, so the extract is the bank as it was before that hold. A hold that lands before the search is found by its `submittedOnDate` (R10).
- **A change after the close that is in no journal** (R10). A block that was placed or taken away on the open date, an identifier that a customer got then, and the undo of a hold (LG6 R38) add no transaction with a date of their own and no journal entry, and Fineract gives none of them a date in the reads of R16. The extract takes them as they stand. The tooling is the only writer, and does none of them between an advance and an extract.
- **Whether Fineract is right.** The extract takes each figure as Fineract gives it. That an account's transactions add up to its balance, and the accounts to the GL, is checked by the control report (LG5 R16) and looked into by the data profile (MG2).
- **A field that the legacy bank does not use.** Fineract can hold a date of birth, an address, a telephone number and much else of a customer, and fees, charges and transfers of an account. The legacy bank holds none of these (LG3 R7; MG6 R9), and the extract reads the members of its tables and no other. An extract of a bank that holds more is another extract (CX4).
- **A GL account with entries in two currencies.** Its running balance is one figure that means nothing (LG2 R4). The extract writes it as Fineract gives it, and the chart of the legacy bank keeps a GL account to one currency.
- **A larger bank.** One request for each customer and one for each account, and every record held in memory until the files are written. At the speed seen, a bank of 17,000 accounts takes about an hour and a half. MG migrates no such bank through Fineract (MG roadmap, section 7, row 11).
- **An advance that was asked, and a write after it on the same date.** `calculateInterest` is sent before the job and the move, and Fineract takes writes while an advance runs (LG4 R15). A deposit that lands on `D` after the account was asked moves the account's figure itself, to `D` again (LG6 R21). The tooling is the only writer while a baseline is built.
- **A hand on a file.** The manifest shows a file that was changed after it was written, when the manifest was not. It shows nothing against a hand that changes both, and an extract that was wrong from the start has a manifest that agrees with it. What finds that is the second path: the control totals and the migration reconciliation (MG roadmap, closing demo, step 8).

## Domain types

In `Migration.Extract`, all its own, and none of them public but the last:

| Type | What it is | What it keeps |
|---|---|---|
| The settings of `extract` | The base address, the tenant, the user and the password (R6). | It exists only with four values in their forms. Its text, and the text of a problem, never holds the password. |
| An amount as text | The digits of one number of Fineract's JSON (R23). | An optional minus sign, digits, and an optional point with digits. It is written as it was read. It offers no arithmetic. |
| A record | One line of one data file, of one of seven kinds (R17 to R21). | Every member of its table, in the order of its table. No id of Fineract's. |
| What was read | `D`, and the records of each kind, as one run read them (R16). | It exists only when Fineract was quiet (R10), the reads agreed (R11), the interest was as at `D` (R14), every running balance was computed (R20) and every record had its key, once (R22). |
| An extract | The seven data files and the manifest, as bytes (R24, R25). | The lines of a file in ordinal order. The manifest holds the size and the SHA-256 of each file as it is written. The same records give the same bytes. |
| What `extract` found | Made, with the SHA-256 of the manifest; or refused, with everything that was found; or failed. | Exactly one of the three. Only the first has written a file. |
| The verbs of the extract part | The one public type: the names of the verbs that the part offers, and for each an operation that takes the arguments, the reader of the environment, the two outputs and a `TimeProvider`, and gives an exit code (R1, R2). | It names nothing of the command's own, and the command names nothing of Fineract's (R3). |

In `Tooling`, the tooling's own:

| Type | What it is | What it keeps |
|---|---|---|
| An advance | LG4's, with whether the interest of every account is asked for (R12). | The order: the interest that is due, the interest of every account, the job, the move. |

## Routes and wire shapes

These are Fineract's routes and shapes, not the bank's. They are what Fineract 1.16.1 sent on 2026-12-30. Paths are below the base address of R6. An error body has the shape LG1 gives.

What the extract reads (R16), in order. Every request is a `GET`. The dates are those of an extract as at 2026-12-05.

| Request | Body of the answer, as far as the extract reads it |
|---|---|
| `/businessdate` | As LG4 gives it. The extract reads the dates of `BUSINESS_DATE` and `COB_DATE`. |
| `/journalentries?limit=1&orderBy=id&sortOrder=DESC` | `{"totalFilteredRecords":3062,"pageItems":[ … ]}`, with the entry of the highest id. The extract reads the total, and the `transactionDate` and the `submittedOnDate` of the entry. |
| `/journalentries?fromDate=2026-12-06&dateFormat=yyyy-MM-dd&locale=en&limit=1` | `{"totalFilteredRecords":0,"pageItems":[]}` on a quiet Fineract (LG5). |
| `/glaccounts` | An array. An entry is shown below. |
| `/taxes/group` | An array. An entry is shown below. |
| `/savingsproducts` | An array of products, as LG2 gives them. The extract reads `id` and the members of the table of `products.jsonl` but the last. |
| `/savingsproducts/1` | The product, with `accountingMappings`, shown below. |
| `/clients?offset=0&limit=200&orderBy=id&sortOrder=ASC` | `{"totalFilteredRecords":137,"pageItems":[ … ]}`. An entry is shown below. `offset` counts entries (LG5 R6). |
| `/clients/6/identifiers` | An array, as MG6 gives it. |
| `/savingsaccounts?offset=0&limit=200&orderBy=id&sortOrder=ASC` | `{"totalFilteredRecords":170,"pageItems":[ … ]}`. An entry is as LG5 and MG6 give it, with the members of the table of `accounts.jsonl`. `offset` counts entries. |
| `/savingsaccounts/1/transactions/search?offset=0&limit=200&orderBy=id&sortOrder=ASC` | `{"total":76,"content":[ … ]}`. An entry is shown below. `offset` counts pages (LG5 R6). |
| `/journalentries?glAccountId=3&toDate=2026-12-05&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=entry_date&sortOrder=DESC` | One entry, as MG6 gives it. The extract reads `transactionDate`. For a GL account with no entry, `{"totalFilteredRecords":0,"pageItems":[]}`, and the next read is not sent. |
| `/journalentries?glAccountId=3&fromDate=2026-12-05&toDate=2026-12-05&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=id&sortOrder=DESC&runningBalance=true` | One entry. The extract reads `organizationRunningBalance` and `runningBalanceComputed`. |

A customer, as the list gives it, with what the extract reads and some of what it does not. An entity has `fullname` where a person has `firstname` and `lastname`:

```json
{ "id": 6, "accountNo": "000000006", "externalId": "C000006",
  "status": { "id": 300, "code": "clientStatusType.active", "value": "Active" },
  "active": true, "activationDate": [2026, 11, 1],
  "firstname": "David", "lastname": "White", "displayName": "David White",
  "gender": {}, "clientType": {}, "clientClassification": {}, "officeId": 1, "officeName": "Head Office",
  "timeline": { "submittedOnDate": [2026, 11, 1], "submittedByUsername": "mifos", "activatedOnDate": [2026, 11, 1] },
  "legalForm": { "id": 1, "code": "legalFormType.person", "value": "Person" } }
```

A GL account, as the list gives it:

```json
{ "id": 3, "name": "Customer deposits (NZD)", "glCode": "2010-NZD", "disabled": false, "manualEntriesAllowed": false,
  "type": { "id": 2, "code": "accountType.liability", "value": "LIABILITY" },
  "usage": { "id": 1, "code": "accountUsage.detail", "value": "DETAIL" } }
```

A tax group:

```json
{ "id": 1, "name": "Withholding tax (NZD)",
  "taxAssociations": [ { "id": 1, "startDate": "2009-01-01",
    "taxComponent": { "id": 1, "name": "Withholding tax 17.5% (NZD)", "percentage": 17.500000, "startDate": "2009-01-01",
      "creditAccount": { "id": 4, "name": "Withholding tax payable (NZD)", "glCode": "2030-NZD" } } } ] }
```

The `accountingMappings` of `SNZD`, in the read of the one product. Each of its nine members has this shape:

```json
{ "savingsReferenceAccount": { "id": 1, "name": "Settlement (NZD)", "glCode": "1010-NZD" },
  "savingsControlAccount": { "id": 3, "name": "Customer deposits (NZD)", "glCode": "2010-NZD" },
  "interestOnSavingsAccount": { "id": 7, "name": "Interest expense (NZD)", "glCode": "5010-NZD" } }
```

A hold that was released, as the search gives it. A hold in place has `"releaseTransactionId": 0`:

```json
{ "id": 146, "transactionType": { "id": 20, "code": "savingsAccountTransactionType.onHold", "value": "Amount on hold" },
  "entryType": "DEBIT", "accountId": 1, "accountNo": "000000001", "externalId": "GEN-20261103-00003",
  "date": [2026, 11, 3], "submittedOnDate": [2026, 11, 3],
  "amount": 4891.630000, "runningBalance": 135402.240000, "reversed": false, "releaseTransactionId": 222 }
```

What an advance writes beyond LG4 (R12):

| Request | Body sent | Body of the answer |
|---|---|---|
| `POST /savingsaccounts/8?command=calculateInterest` | None. | `{"officeId":1,"clientId":5,"savingsId":8,"resourceId":8}` |

The files of an extract are the bank's own, on the legacy side. One record of each kind, as an extract of that default bank would hold it. The figure of interest and its date are what that bank showed on 2026-12-30, before R13: in a baseline that was built since, the date is 2026-12-05.

```json
{"externalId":"99-0001-0000045-000","client":"C000005","product":"SNZD","currency":"NZD","status":"savingsAccountStatusType.active","subStatus":"SavingsAccountSubStatusEnum.none","submittedOnDate":"2026-11-01","approvedOnDate":"2026-11-01","activatedOnDate":"2026-11-01","closedOnDate":null,"nominalAnnualInterestRate":"3.650000","withHoldTax":true,"allowOverdraft":false,"taxGroup":"Withholding tax (NZD)","lastActiveTransactionDate":"2026-11-24","savingsAmountOnHold":null,"accountBalance":"7970.950000","availableBalance":"7970.950000","totalDeposits":"9004.070000","totalWithdrawals":"1051.980000","totalInterestEarned":"23.660000","totalInterestPosted":"22.860000","totalWithholdTax":"4.000000","interestNotPosted":"0.800000","lastInterestCalculationDate":"2026-12-01","interestPostedTillDate":"2026-12-01"}
{"externalId":"C000006","status":"clientStatusType.active","legalForm":"legalFormType.person","firstname":"David","lastname":"White","fullname":null,"displayName":"David White","activationDate":"2026-11-01","submittedOnDate":"2026-11-01","activatedOnDate":"2026-11-01","closedOnDate":null}
{"glCode":"2010-NZD","name":"Customer deposits (NZD)","type":"accountType.liability","usage":"accountUsage.detail","disabled":false,"manualEntriesAllowed":false,"runningBalance":"2421927.740000","runningBalanceDate":"2026-12-05"}
{"client":"C000006","documentType":"IRD number","documentKey":"81492026","status":"clientIdentifierStatusType.active"}
{"shortName":"CNZD","name":"Corporate account (NZD)","currency":"NZD","decimalPlaces":2,"nominalAnnualInterestRate":"0.000000","interestCompoundingPeriodType":"savings.interest.period.savingsCompoundingInterestPeriodType.monthly","interestPostingPeriodType":"savings.interest.posting.period.savingsPostingInterestPeriodType.monthly","interestCalculationType":"savingsInterestCalculationType.dailybalance","interestCalculationDaysInYearType":"savingsInterestCalculationDaysInYearType.days365","withHoldTax":false,"allowOverdraft":false,"isDormancyTrackingActive":false,"taxGroup":null,"accountingRule":"accountingRuleType.cash","accountingMappings":{ … }}
{"group":"Withholding tax (NZD)","component":"Withholding tax 17.5% (NZD)","percentage":"17.500000","creditAccount":"2030-NZD","startDate":"2009-01-01"}
{"account":"99-0001-0000002-000","date":"2026-11-03","submittedOnDate":"2026-11-03","transactionType":"savingsAccountTransactionType.onHold","entryType":"DEBIT","amount":"4891.630000","runningBalance":"135402.240000","reversed":false,"externalId":"GEN-20261103-00003","released":true}
```

The manifest (R25), which is one line. It is shown here on several, and each SHA-256 cut short:

```json
{"form":1,"asAt":"2026-12-05","files":[
{"name":"accounts.jsonl","bytes":123456,"sha256":"5f2c…"},
{"name":"customers.jsonl","bytes":34567,"sha256":"09ab…"},
{"name":"gl-accounts.jsonl","bytes":3456,"sha256":"c41d…"},
{"name":"identifiers.jsonl","bytes":17890,"sha256":"7e30…"},
{"name":"products.jsonl","bytes":3210,"sha256":"aa71…"},
{"name":"taxes.jsonl","bytes":321,"sha256":"1b9f…"},
{"name":"transactions.jsonl","bytes":456789,"sha256":"e2d4…"}]}
```

What the verb writes to standard output when an extract is made: one line `as-at` with `D`; one line for each data file, in the order of the manifest, with its name and the number of its records; one line `seconds` with how long it took, as a whole number; and last one line `extract` with the SHA-256 of the manifest.

## Test list

The tests of R1 to R11 and R14 to R29 are in `tests/Migration.Tests`, `tests/Migration.Extract.Tests`, `tests/FineractStandIn.Tests` and `tests/Architecture.Tests`. The tests of R12 and R13 are in `legacy/tests/Tooling.Tests`, written as LG4's are. Every test of an extract runs the verb against a Fineract stand-in that the test filled, into a folder of the test's own under the system's folder for temporary files, with a `TimeProvider` of the test's own, and reads the files that it wrote.

What the stand-in learns (R30). It still does only what a rule of LG says.

| What a test asks of it | What it then holds and answers | Rule |
|---|---|---|
| A customer, with its customer number, a legal form, names and dates | An entry of `GET /clients`, in pages that `offset` counts by entries, with `totalFilteredRecords`. | LG5 R6 and R8 |
| An identifier of a customer | An entry of `GET /clients/{id}/identifiers`, and `[]` for a customer with none. | LG6 R73 |
| An account, as before, now with its customer | An entry of `GET /savingsaccounts`, in pages, with `clientId`, `savingsProductId`, the `timeline`, the `subStatus`, the account's own rate, and a `summary` worked out from the transactions that it holds. | LG5 R9 and R12; LG6 R72 and R74 |
| A figure of interest and its date, for an account | `summary.interestNotPosted` and `summary.lastInterestCalculationDate`. The stand-in works out no interest. | LG5 R13; LG6 R21 |
| A hold, and its release | As before, and the hold then carries the id of its release as `releaseTransactionId`. | This spec, as seen |
| The search of an account's transactions by Fineract's id | `total` and `content`, in pages that `offset` counts by pages, in the order of the ids. | LG5 R6 and R10 |
| A GL account, with its `glCode` and its type | An entry of `GET /glaccounts`. Every transaction that moves money gets its second journal entry, on the GL account that its product names. | LG2 R3 and R9; LG6 R41 |
| The job that gives running balances | The latest entry of a GL account, by `entry_date` and then by id, with `organizationRunningBalance`, and `runningBalanceComputed` true when the job has run since the entry was made. `GET /journalentries` with no filter gives the number of all entries, and by `orderBy=id` the one that was made last. | LG6 R43 and R81 |
| A product with its accounting, and a tax group | `GET /savingsproducts`, `GET /savingsproducts/{id}` with `accountingMappings`, and `GET /taxes/group`. | LG2 R6 to R9 |
| A customer, an account or a transaction dated or booked as the test says | The `timeline` and the two dates of a transaction as given. | LG6 R11 and R12 |

"The small bank" of the tests below is one that a test puts into the stand-in: three customers, of whom one is an entity and one has two identifiers; five accounts on two products in two currencies, of which one is closed, one is blocked for debits and one was never approved; deposits, withdrawals, an interest posting with its tax, an undone withdrawal, a hold that was released and one in place; the business date 2026-12-06 with 2026-12-05 closed; the job run; and each active account that has held money with a figure of interest as at 2026-12-05.

### R1 to R4 The projects, and Fineract's name

- The architecture test passes on the repository with the two projects and their two test projects in it, and `MyBank.slnx` lists all four.
- The table of the architecture test has nineteen rows. `Migration.Extract` may reference `Primitives` and nothing else, and only `Migration` may reference it. A reference from `Migration.Extract` to `Core.Ledger`, to `Backends.Fineract` or to `Platform`, and one from `BankApi` to `Migration.Extract`, are each a failure that names ADR 0001 point 5.
- The check of Fineract's name: a literal `fineract-base` in `Migration.Extract`, and a type `MyBank.Migration.Extract.FineractClient`, are no failure. The same literal in `Migration`, and a type with the name in `Migration`, are each a failure that names ADR 0001 point 9. So are both in `Core.Ledger`, as before.
- The clock check: `DateTime.UtcNow` in `Migration.Extract` is a failure that names ADR 0003 point 7, and a type there that derives from `TimeProvider` is one. Neither is a failure in `Migration`.
- `Migration.Extract` declares no package. Its assembly has one public type.

### R5, R6 The command, and its settings

- `extract` with no folder, with two folders, no verb, and a verb that the command does not have: each exits with `2`, standard error names the verbs, and the stand-in was sent nothing.
- With the four variables set, and a stand-in that holds the small bank: `extract <folder>` exits with `0`, and standard output has the lines of "Routes and wire shapes" in their order.
- A variable that is missing; a base address with a query; a tenant with a space; a password with a control character: each exits with `2`, standard error names the variable, the stand-in was sent nothing and no folder was made. With two problems, both are named.
- A password `p@ss-9Zq` is in no line of either output and in no file, in a run that is made, in one that is refused, and in one whose settings are wrong.

### R7 The client

- Every request carries the tenant header, the basic credential and `Accept: application/json`, and goes below the base address, also when the base address ends with `/`.
- A stand-in that answers `401`: exit `1`, and standard error says that the credential was refused. A refusal with `404` and `error.msg.resource.not.found`: exit `1`, with the path and the error code. A status `500` with a body that is no JSON: exit `1`, unexpected. No response within 60 seconds of the test's clock: exit `1`, unreachable. In each the folder is not there or is empty.
- The requests that the stand-in kept were sent one after another: none began before the one before it was answered.
- A canned response of each route of R16 is read into the records that its file holds.

### R8 to R11 As at `D`

- **Only reads.** In every test of this list in which the verb ran, the stand-in was sent no request that is not a `GET`. After an extract the stand-in holds what it held.
- **`D`.** With the business date 2026-12-06 and `COB_DATE` 2026-12-05, the manifest says `2026-12-05`. With no business date, with no `COB_DATE`, and with the business date 2026-12-08 beside `COB_DATE` 2026-12-05: refused, exit `1`, no file.
- **Not quiet.** Each of the six alone refuses the extract, and the refusal names it: a journal entry dated 2026-12-06; a customer activated on 2026-12-06; an account approved on 2026-12-06; a deposit dated 2026-12-06; a deposit dated 2026-12-03 with the `submittedOnDate` 2026-12-06; and a deposit of 2026-12-03 that was undone on 2026-12-06. One that was undone on 2026-12-05 refuses nothing. With two accounts that each have such a transaction, both account numbers are named.
- A deposit dated 2026-12-03 with the `submittedOnDate` 2026-12-05 does not refuse it.
- **Reads that do not agree.** A customer that is added between two pages of the list; a deposit that the test books just before the last read of the journal; a business date that the test moves just before the last read of it; and an account whose `clientId` no customer of the list has: each fails with the words of R11, exit `1`, and no file.

### R12, R13 The advance, and `rebuild`

In `Tooling.Tests`. The legacy tooling's stand-in for Fineract learns `calculateInterest`: it gives the account the business date as its `lastInterestCalculationDate`, and a figure of the test's own making.

- `advance 2026-11-05 calculate-interest`, with the stand-in holding four active accounts, one closed and one never approved: the handler saw the list of accounts, then four `calculateInterest`, in the order of the list, then the job, then the move. No interest is due, and no `postInterest` was sent. The output has one line with the number 4.
- `advance 2026-12-01 calculate-interest`: every `postInterest` came before the first `calculateInterest`, and the list of accounts was read once.
- `advance 2026-11-05` sends no `calculateInterest`, and its output has no such line.
- A `calculateInterest` that is refused stops the advance: exit `1`, the account is named, the job was not started and the date has not moved. The same advance again sends all four again and ends.
- With the business date at 2026-11-06 already, `advance 2026-11-05 calculate-interest` sends nothing after its two reads, and says that the interest was not worked out by this run.
- `advance 2026-11-05 interest`, and `advance 2026-11-05 calculate-interest migration`: exit `2`.
- `rebuild last=2026-11-03`, with the stand-ins: the advances of 2026-11-01 and 2026-11-02 send no `calculateInterest`, and the advance of 2026-11-03 sends one for each active account. `rebuild migration last=2026-11-03`: the same, and `corrupt` comes after the last advance.
- After a rebuild of the stand-in's bank, its control report has one date in its lines of interest.

### R14 Interest as at `D`

- The small bank is extracted. Each active account that has held money has `"lastInterestCalculationDate":"2026-12-05"`. The active account that never held money has `null` there and `"interestNotPosted":"0"`, in the digits that the stand-in sent.
- One active account with a figure as at 2026-12-01: refused, exit `1`, and the refusal names the account and that date. With two such accounts, both are named. An active account with no date and a figure of 0.01 is refused too.
- The closed account has a figure of 4.43 as at 2026-11-20, its closing date: the extract is made, and the record holds both as they are.
- An account that was never approved has neither, and the extract is made.

### R15 What LG6 gains

A behaviour check, written as LG6's are, on a check customer and check accounts dated in the past (LG6 R6).

- **R84.** An account on `SNZD`, activated on 2026-11-01, with no money: `calculateInterest` is answered `200`, the account has no transaction, `interestNotPosted` is zero and there is no `lastInterestCalculationDate`. An account on `CNZD` with 10,000.00 from 2026-11-01: the same, with one transaction before and after. An account on `SNZD` with 10,000.00 from 2026-11-01, after `postInterest`: its `lastInterestCalculationDate` is the business date, and after each of two `calculateInterest` the figure, the date and the number of its transactions are what they were. That account is then closed with `withdrawBalance` true on the business date: its figure is above zero, its date is the business date, and a `calculateInterest` is answered and leaves both.
- Without `MYBANK_LEGACY_TEST_FINERACT_WRITES` it is skipped, as LG6 R2 says.

### R16 to R23 What is read

- **The order.** For the small bank, the paths that the stand-in kept are those of R16, in that order: the identifiers of each customer after the last page of customers, the search of each account after the last page of accounts, the two reads of each GL account last but for the two reads of R11.
- **Pages.** With 450 customers and 450 accounts in the stand-in, the lists were asked at the offsets 0, 200 and 400, and each file has 450 lines. An account with 450 transactions was searched at the offsets 0, 1 and 2.
- **Customers.** A person has `firstname` and `lastname`, and `"fullname":null`. An entity has the opposite. A closed customer is there, with its `closedOnDate`.
- **Identifiers.** A customer with `IRD number` and `Passport` has two records. The keys `49-091-850`, `applied for C000123` and one with a `"` in it come as they are, the last escaped as JSON asks. A customer with none has no record.
- **Accounts.** The blocked account has `"subStatus":"SavingsAccountSubStatusEnum.blockDebit"`. The account that was never approved has `null` for every date but `submittedOnDate`. An account whose rate is 3.65 on a product whose rate is 4.38 has `"nominalAnnualInterestRate":"3.650000"`, and the product's record `"4.380000"`.
- **A balance that its transactions do not explain.** The test gives one account a balance of -37.50 and another one of 4,919.204, by the hook of CH9 R33. The extract is made, and holds `"-37.500000"` and `"4919.204000"`.
- **Transactions.** Every transaction of the small bank is one record. The undone withdrawal has `"reversed":true`. The interest posting has `"externalId":null`. The hold that was released has `"released":true`, the one in place `"released":false`, and a deposit `"released":null`. The amounts of the holds in place of each account add up to its `savingsAmountOnHold`.
- **GL accounts.** Each GL account with an entry has the figure of the stand-in's latest entry and its date. A GL account with no entry has `null` for both, and its second read was not sent. With a back-dated deposit that was booked before the last run of the job, the figure is that of the entry that is latest by date, and not of the one with the highest id.
- When the job has not run since the last entry of one GL account: refused, exit `1`, and the refusal names the `glCode`.
- **Products and tax.** A product's record has its nine mappings by `glCode`, in the ordinal order of their names. A product with no tax group has `"taxGroup":null`. A tax group with two components has two records.
- **Keys.** A customer with no `externalId`, an account with none, and two accounts that the test gives one `externalId`: each refuses the extract, standard error names Fineract's ids, and no file is written.
- **No id.** In the extract of the small bank, whose ids the test set to numbers above 900,000: no file holds one of those numbers, `accountNo`, `mifos`, `"id"` or the stand-in's address.
- **Amounts.** `0`, `0.000000`, `250000.000000` and `-37.500000` are each written with those digits. An amount that the stand-in sends as `1.0E+3`, and one that it sends as a JSON string, fail the extract as unexpected.

### R24 to R29 The files

- The extract of the small bank has eight files, with the names of R24 and `extract.json`. Each data file is UTF-8 with no byte order mark, each line ends with a line feed and parses as one JSON object, and the members of each line are those of its table, in its order.
- The lines of each file are in ordinal order. A customer named `Zoë O'Neil` is written with those characters.
- A bank with no identifier and no transaction has two empty files, and the manifest gives each the size `0` and the SHA-256 of nothing.
- **The manifest** is one line. Its `asAt` is `D`, its files are the seven in ordinal order, and the size and the SHA-256 of each are those of the file on the disk. The last line of standard output holds the SHA-256 of the manifest's bytes.
- **The same extract.** Two extracts of one stand-in are the same, byte for byte. So are the extracts of two stand-ins that were filled with the same bank in another order and with other ids, and one made with the test's clock a year on.
- **The folder.** A folder that does not exist is made. An empty one is taken. One that holds a file; one inside a folder that holds an entry `.git`, as a folder or as a file; and a path that is a file: each is refused, exit `1`, and the stand-in was sent nothing. Where the system has such permissions, the folder and each file are for their owner alone.
- A refusal of R10 or R14 leaves a folder that was not there not there, and one that was empty empty.
- A second `extract` into the folder of the first is refused.
- **No control total.** For review: `Migration.Extract` has no code that adds amounts or counts records by a state, and the manifest has the three members of R25 and no other.

### R30, R31 The stand-in, and the legacy-bank checks

- `FineractStandIn.Tests`: for each canned response of the extract, the stand-in is put into the state that the response was taken from, is sent the same request, and answers every member that the extract reads with the same JSON type and the same value, a number with the same text (CH9 R34).
- The legacy-bank checks, with both variables set, against a baseline of either bank that was built since R13. Each uses the real client, and none writes.
  - Without `MYBANK_TEST_FINERACT`, and with it and without the password, each is reported as skipped, with a reason that names the variable.
  - Each route of R16 answers in the shape of its canned response: every member that the extract reads is there, with the same JSON type.
  - An extract is made, and exits with `0`. A second, into another folder, has the same manifest.
  - The lines of `customers.jsonl` and of `accounts.jsonl` are as many as `totalFilteredRecords` of a read of each list by the check.
  - For the first, the middle and the last account of `accounts.jsonl`: `GET /savingsaccounts/external-id/{account number}` gives the balance, the amount on hold and the figure of interest of the record, digit for digit.
  - Every record of an active account has `D` as its `lastInterestCalculationDate`, or `null` with a figure of zero.
  - For each `glCode`, the record's `runningBalance` is the figure of that GL account in Fineract's report `Trial Balance Table` as at `D`, or `null` where the report has no row: the two paths agree on this bank.

### R32, R33

No automated test. R33 is for review.

R13, R26, R32, and what the tests above cannot show of the verbs, are shown by hand, once, and again by the closing demo of the roadmap:

1. `rebuild`. The time of its last advance is noted. `report`, into a file outside the repository: it exits with `0`, and its lines of interest give one date, 2026-12-05. With `MYBANK_LEGACY_TEST_FINERACT` set, the live checks of LG1 to LG5 pass, the one that holds the report's SHA-256 with its new figure.
2. With the four variables of R6 set: `extract`, into a folder outside the repository. It exits with `0`. The time and the last line are noted.
3. `extract` into a second folder. The last line is the same, and the two folders are the same, byte for byte.
4. With the variables of CH9 R36 set, the legacy-bank checks of the extract pass, and those of CH9 still do.
5. `backup`. `rebuild` again, and `extract` into a third folder: the last line is that of step 2.
6. `rebuild migration`. The time of its last advance is noted. `report` exits with `3`, as MG6 says. `extract` exits with `0`, and the time is noted. An account that `dirt 2026-12-05 migration` names under `below-zero` has that amount, with six decimal places, as its `accountBalance` in `accounts.jsonl`: the extract did not put it right. One under `fraction` has its fraction. With `MYBANK_LEGACY_TEST_BANK` set to `migration`, the live checks of MG6 pass, the one that holds the report's SHA-256 with its new figure. The legacy-bank checks of the extract pass.
7. Through Fineract's API, by hand, a deposit of 1.00 on one account, dated 2026-12-06. `extract` exits with `1` and names the account and the journal entry's date (R10).
8. `advance 2026-12-06`, without the word. `extract` exits with `1`: it names the accounts whose figure is not as at 2026-12-06 (R14).
9. `restore` from the backup of step 5. With both variables of LG6 set, the behaviour checks pass, the one of R84 among them. `restore` or `rebuild` afterwards (LG6 R7).
10. The times of steps 1, 2 and 6 are written into the guide and into `legacy/README.md`.

## Behaviour commits

The legacy tooling comes first, so that a baseline that can be extracted exists before the extract's canned responses are taken from one. Steps marked "wiring" have no logic and are exempt from test-first. After every commit but a red one, `dotnet test` passes at the root and in `legacy/`.

1. **What LG6 gains** (R15). A behaviour check and no production code, so no red: the check is shown to assert, by one run with an expected figure changed, and is then shown to be skipped without each variable and to pass against a baseline (LG6, "Behaviour commits"). LG6 gets R84 to R86 in this commit, and a rule that the check shows to be wrong is corrected in it.
2. **An advance works out every account's interest** (R12). The tooling's stand-in learns `calculateInterest`. LG4 and LG1 R19 change in the green commit. Red, then green.
3. **`rebuild` asks for it** (R13). Red, then green. The figures of LG5 R24 and of MG6 R41 are written into their checks in the green commit, each from the report of a bank that was rebuilt with it.
4. **The two projects, and where Fineract's name may stand** (R1 to R4): the projects with a command that knows no verb, the row of the table, the name check and the clock check. ADR 0001 is amended in the green commit. Red, then green, in `Architecture.Tests`.
5. **The command and its settings** (R5, R6). Red, then green.
6. **The client** (R7), against canned responses, which are taken in this step from the baseline of step 3. Red, then green.
7. **The stand-in learns the lists** (R30), held to the canned responses. Tests and a library of the tests, so the red is a test of `FineractStandIn.Tests` that fails on a member that the stand-in does not answer yet.
8. **As at `D`, a quiet Fineract, and reads that do not agree** (R8 to R11). The verb reads and writes no file yet: its tests assert the refusals and the requests. Red, then green.
9. **Customers and identifiers, and the form of a data file** (R17, R22 to R24, R27): the first two files, the folder, the keys and the amounts. Red, then green.
10. **Accounts, with the interest as at `D`** (R14, R18). Red, then green.
11. **Transactions and holds** (R19). Red, then green.
12. **GL accounts, products and tax** (R20, R21). Red, then green.
13. **The manifest, and the same extract** (R25, R26, R28, R29): the manifest, the lines of standard output, and the same bytes from the same bank. Red, then green.
14. **The legacy-bank checks** (R31). Tests and no production code: written, shown to be skipped without each variable, and passed once against a baseline of each bank.
15. **Wiring: how to work** (R32, R33). The guide, `legacy/README.md`, `build-and-test.md`, and the ten steps shown by hand, with the times seen.

On 2027-01-02, after the review of MG:

16. **An undo after the close** (R10). Red, then green. Shown by hand on a restored default bank: after the undo of a deposit of 36,450.86 that is dated 2026-12-03, on `99-0001-0000002-000`, the extract of the build before exits with `0` and has the balance without it, and the one after this step exits with `1` and names a journal entry dated 2026-12-03 that was made on 2026-12-06.

`Migration` and `Migration.Extract` declare no package, and neither does `Tooling`.

MG4 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md) | Section 7, rows 13 and 14, which this spec decides; row 5, what it decides of the check. The tracking table, and section 9. |
| With this spec | [../glossary.md](../glossary.md) | The term "Legacy side". |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| Step 1 | [lg6-verifying-fineracts-behaviour.md](lg6-verifying-fineracts-behaviour.md) | R84 to R86, with the check of R84 in its test list. R21 and R48: where the advance uses them. "LG6 leaves these to later items": what MG4 took up. |
| Step 2 | [lg4-advancing-the-business-date.md](lg4-advancing-the-business-date.md), [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md), [mg6-the-bank-that-is-migrated-and-its-dirty-data.md](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) | LG4 R7, R14 and R16: the word, the order of an advance and its line. LG1 R19: the word of `advance`. MG6 R3: that `advance` takes this word and no input word. |
| Step 3 | [lg4-advancing-the-business-date.md](lg4-advancing-the-business-date.md), [lg5-control-reports.md](lg5-control-reports.md), [mg6-the-bank-that-is-migrated-and-its-dirty-data.md](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) | LG4 R18, R20 and R21: the last advance of a rebuild, and what a baseline then holds. LG5 R13, R24 and "What these rules do not see": interest as at `D` in a baseline, and the new figure. MG6 R29, R32, R41 and R42: where the write before `corrupt` is made, and the new figure. |
| Step 4 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments; [../adr/README.md](../adr/README.md) | Points 5, 9 and 10, and "What is left open": `Migration` and `Migration.Extract`, what each references, and the check. |
| Step 4 | [sk1-solution-and-reference-checks.md](sk1-solution-and-reference-checks.md), [sk4-code-checks-of-the-architecture-test.md](sk4-code-checks-of-the-architecture-test.md), [ch9-the-fineract-adapter-reading.md](ch9-the-fineract-adapter-reading.md) | SK1 R2 and R7: the nineteenth row. SK4 R5: `Migration.Extract` among the projects that the clock check covers. CH9 R6: the second place, and `Migration` among the projects that are looked into. |
| Step 7 | [ch9-the-fineract-adapter-reading.md](ch9-the-fineract-adapter-reading.md) | R31, R32 and R34, and the table "The stand-in": what the stand-in learns, and the canned responses of the extract. |
| Step 14 | [ch9-the-fineract-adapter-reading.md](ch9-the-fineract-adapter-reading.md) | R36 and R38: that the extract has legacy-bank checks of its own, under the same variables. |
| Step 15 | `docs/guides/migration-tool.md`, which this step adds, [../guides/build-and-test.md](../guides/build-and-test.md), [../README.md](../README.md) | The new guide, and its place in the list of guides. The two test projects and the checks. |
| When MG4 lands | [../glossary.md](../glossary.md), [../overview.md](../overview.md) | "Extract" and "Migration tool", as built, and "Advance", with the interest of every account. Section 4.6: that the extract only reads, and what makes the interest as at one date. |
| When MG4 lands | [../adr/0010-what-a-migration-brings-into-the-new-core.md](../adr/0010-what-a-migration-brings-into-the-new-core.md), Amendments | Point 4: where the archive is, and that it is kept with the package. Point 31: how the figure as at the close of `D` is had. |
| When MG4 lands | [../README.md](../README.md), [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md) | "Current work", the tracking table, and rows 13 and 14 with what was measured. |
