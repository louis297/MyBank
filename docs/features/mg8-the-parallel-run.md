---
title: "MG8: The parallel run"
status: accepted
language: en
created: 2027-01-01
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/mg-migration.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0009-accrual-interest-payment-and-withholding-tax.md
  - docs/adr/0010-what-a-migration-brings-into-the-new-core.md
  - docs/features/lg1-fineract-running-locally.md
  - docs/features/lg3-the-generator.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/features/sk4-code-checks-of-the-architecture-test.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg5-control-reports.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/pe1-products.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/features/mg4-the-extract.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg9-transform-and-package.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
  - docs/features/mg7-the-mock-run-by-one-command.md
  - docs/guides/migration-tool.md
  - docs/guides/mg-closing-demo.md
  - docs/guides/build-and-test.md
---

# MG8: The parallel run

The ninth and last item of the [MG roadmap](../roadmaps/mg-migration.md). It stands on [MG7](mg7-the-mock-run-by-one-command.md) R1 to R8, R13 and R15 for the mock run that it starts from and for the form of a script; on [MG5](mg5-load-and-the-migration-reconciliation.md) R2 to R7 and R34 for the verbs of the bank's side, their settings and the reader of a package; on [MG4](mg4-the-extract.md) R5, R8 to R14 and R24 to R28 for the extract; on [MG2](mg2-data-profiling-and-the-mapping-spec.md) R23, R25, R27 and R32 for what a migrated account and its customer brought; on [MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) R3, R4, R9 to R20 and R25 to R29 for the plans of a bank with dirty data and for the impossible states; on [LG3](lg3-the-generator.md) R16 to R29 and [LG4](lg4-advancing-the-business-date.md) R7 to R20 for the plan, the booking and the advance; on [LG6](lg6-verifying-fineracts-behaviour.md) R15, R16, R18, R19, R23, R35, R82, R83 and R88 for what Fineract does; on [ADR 0009](../adr/0009-accrual-interest-payment-and-withholding-tax.md) points 8, 21, 29, 31 and 42; and on [ADR 0010](../adr/0010-what-a-migration-brings-into-the-new-core.md) points 25, 31 and 39 to 41.

This spec was written on 2027-01-01, when MG7 had landed, was accepted on that day, and has landed. The user decided row 30 of section 7 of the roadmap on the same day, before it was written.

## Summary

After a mock run the two cores hold the same customers, accounts, balances and accrued interest as at one business date, and a reconciliation proves it. That proves the transfer. It does not prove that the new core, carrying on from there, pays what the legacy core would have paid. MG8 adds the **parallel run**: one command gives both cores the same business for the same business dates, across a month end, closes each date in both, and compares every account: its state, what is on hold, the interest it was paid, the tax that was withheld, and its balance. A difference is explained by an **allowed difference rule**, or the run fails.

It adds:

- the script `parallel-run.sh`, at the root of the repository. It runs six parts in order: the plans, the legacy bank's side, the second extract, the legacy figures, the new core's side, and the comparison;
- in the legacy tooling the verb `extend`, which carries a bank on from its baseline: it books and advances each business date up to a last one, and first puts right the balances that `corrupt` wrote;
- on the legacy side of the migration tool the verb `figures`, which reads the second extract and writes the **legacy figures**: what the legacy bank did to each account in the run, in the bank's words;
- on the bank's side the verb `forward`, which books the plans in the new core through its public interfaces, has each date closed, and asks the core's own comparisons after each close (row 30);
- on the bank's side the verb `compare`, which sets the loaded core against the legacy figures, applies eight allowed difference rules, and writes the **parallel run report**;
- one rule of LG6, for a year of 366 days, with a behaviour check;
- tests of the script with stand-in tools, as MG7 has them, and tests of the four verbs that need no Fineract;
- step 10 of the guide of the closing demo.

It adds no project, no route, no schema script, no step of EOD, no setting of a host and no health check, and nothing under `docs/contracts/`. `Core.*` does not change. When MG8 has landed, the repository has one new file at its root:

```
parallel-run.sh
```

It makes the choices the roadmap and the specs before it left to it.

| Left by | Choice | Rule |
|---|---|---|
| Row 27: where the same business comes from | **The plans of the generator**, as files. The verb `plan` has written the text of a plan since LG3, and the plan of a date after the stretch follows from the input as any plan does (MG6). The script has it written for each date of the run. The legacy tooling books those plans in Fineract, and the migration tool reads the same files and books them in the new core. No new form of file is needed for the business. | R13, R17 |
| Row 27: how each core is given it | The legacy bank by a new verb, `extend`, which is `rebuild` without its beginning. The new core by a new verb, `forward`, through `Core.Accounts` and `Core.Interest`, as an operator's request would go. A date of the new core is closed by a close request, which `bank-worker` carries out: the migration tool still closes no date itself. | R10, R16 to R20 |
| Row 27: the length | From the day after `D` to a **last business date** that the run is given, with exactly the one first day of a month between them that the rules are written for. The closing demo runs from 2026-12-06 to 2027-01-04: 30 business dates. | R9 |
| Row 27: the comparison's legacy side | **A second extract**, as at the last date, and a file made from it on the legacy side, so that nothing on the bank's side reads Fineract's words (MG roadmap, principles 3 and 4). | R14, R15 |
| Row 28; LG6 R65; ADR 0009 point 42 | **Eight allowed difference rules**, `AD1` to `AD8`. Two leave an account out of the comparison from one step on. Two hold a figure of the new core to what its own rules have it do, and not to the legacy bank's. Three give a difference a formula and a margin. One is about a state. The balance has no rule: it is held, exactly, to what the interest and the tax differ by. | R25, R26 |
| Row 22; ADR 0010 point 41 | Business that rewrites history behind an interest payment, or before the migration, is booked in Fineract, as its plan says, and not in the new core. The account leaves the run at that step, by `AD1`. | R18 |
| Row 29 | A corporate account is paid interest by the new core alone. Its interest and its tax are held by `AD3` to what the new core has to pay and to withhold, and its balance to them. | R25, R26 |
| Item MG8: an account that only one core closed or made dormant | An account that the plan pays out and closes is closed in the new core in the new core's way, and leaves the run there (`AD2`). An account that the new core made dormant is compared in its money like any other (`AD8`). | R17, R25 |
| Row 12; MG6 R29; MG9 | **The accounts with an impossible state are put right first, and compared like any other.** See the second point below. | R11 |
| Row 30 | Decided by the user: the migration tool asks. `forward` reads the proof run, asks for the comparison of interest and reads the tax report after each close, and `compare` says all three once more at the end. | R21, R28 |
| Item MG8: a 29 February | One rule of LG6, seen by a behaviour check on an account that is dated into February 2024. No parallel run crosses a 29 February. | R30 |

Seven of these differ from what the roadmap suggested, or go further than it asked. The user accepted them with this spec, on 2027-01-01.

1. **The legacy tooling writes no new file.** Row 27 suggested a file of the deposits, withdrawals and holds of each date. The text of a plan is that file, and it holds more: closings, undone and back-dated transactions, and new customers. R17 says what the new core does with each kind of step.
2. **The accounts with an impossible state are compared.** Row 12 and MG6 R29 expected that the parallel run leaves them out by a rule that names them. It cannot leave them as they are: Fineract refuses a hold on an account whose written balance is below zero (LG6 R82), and the plan of 2026-12-15 has such a hold, so the booking of that date would stop. `extend` therefore asks Fineract to work out the interest of each such account before it books anything, which puts the written balance right (LG6 R83). Both cores then hold what the account's transactions give, which is what `CR7` brought, and no rule is needed for them.
3. **A customer or an account that the legacy bank opens after `D` is not in the run.** The new core issues its own numbers, so such an account could not keep its number. A parallel run is of the migrated state (glossary, "Parallel run"). The report counts what was left out.
4. **Two of the rules have no bound.** Principle 8 of the roadmap asks of a rule how large the difference may be. `AD1` and `AD2` say instead from which step an account is no longer compared, and the report names each such account. The migration bank has two of them in thirty dates.
5. **A run has one interest payment date.** The rule for interest on withheld tax (`AD5`) is written for the first payment after a migration. A run that would reach a second first day of a month is refused (R9): it needs a rule that this spec does not have.
6. **What is on hold is compared too**, and so is the state. The item names the balance, the interest and the tax. A hold or a release that one core missed moves none of them.
7. **The run has no legacy-bank check.** A parallel run writes a month of business into the legacy bank, takes half an hour, and leaves a bank that is no baseline. It is shown by hand (R32).

MG8 leaves these to later items:

- a parallel run under a consumer, with the channel store and the payments module's store moved (CO2, CO4). The business of this run comes from a plan, and no payment instruction is in it;
- a parallel run on the VPS, and how long the two cores run side by side before a cutover (CO3, CO5);
- a run that crosses two interest payment dates, which needs a rule first (R9);
- accounts that are opened after the migration in both cores (CX);
- fewer round trips in the pay step and in a taking on (MG roadmap, section 7, row 31).

### What was found while this spec was written

No code was changed for this spec, and no bank was written to. The legacy tooling was built and its verbs `plan` and `dirt` were run, which ask nothing of Fineract. The figures below were worked out on 2027-01-01 from those plans and from the extract and the package of a mock run of the migration bank, as at 2026-12-05, by a calculation that was written for this spec and is not kept.

- **The plans of 2026-12-06 to 2027-01-04**, thirty business dates of the migration bank, have 4,092 steps. 3,111 of them are on the 425 accounts that the package brings: 1,479 deposits, 1,089 withdrawals, 264 holds, 264 releases, 10 closings of accounts that never held money, 4 undone transactions and 1 back-dated deposit. No account that was taken on is blocked or paid out in those dates. The other 981 steps open 129 customers and 157 accounts, give 109 tax numbers, and are the business of those new accounts.
- **Two accounts rewrite history.** `99-0001-0004038-000` has a transaction of 2026-12-03 undone on 2026-12-06. `99-0001-0004011-000` gets a deposit on 2026-12-20 that is dated 2026-11-28. The other three undone transactions are of the run itself and are undone in the month in which they were booked.
- **A hold on a balance below zero.** `corrupt` wrote a balance of -224.14 into `99-0001-0002649-000`. The first step of that account after `D` is a hold of 402.47, on 2026-12-15. Fineract refuses a hold on such a balance (LG6 R82), and `book` stops at a refusal (LG3 R28). So a parallel run that left the impossible states alone would stop on its tenth date. The other account below zero and the seven with a fraction meet a deposit, a withdrawal or a release first.
- **What Fineract posts was worked out from the extract.** By LG6 R15, R16 and R18, the interest of a month is the sum over its days of the balance without the tax taken off, times the account's rate over 365, rounded once half to even. That gives 400 of the 401 interest postings of 2026-12-01 to the minor unit, and all 425 figures of interest earned and not yet posted as at 2026-12-05. The one posting that it misses by 0.01 is of `99-0001-0002593-000`, a long unused account with seventeen months of postings. The reason was found on 2027-01-02: Fineract works interest out on the interest of earlier months as it was before it was rounded (LG6 R88). With that, every one of them is right, and so is every posting of earlier months: 511 in this bank and 140 in the default one.
- **What the two cores will pay on 2027-01-01** was worked out in the same way, with the plans as the business and ADR 0009 for the new core. Of the 425 accounts, 2 leave the run (`AD1`) and 6 are corporate (`AD3`). Of the other 417, the interest is equal on 198. It differs on 219: by 0.01 on 193 of them, by 0.02 on 19, and by 0.03 to 0.10 on 7. (The calculation had 197, 220 and 194. The run of R32 has these, and nothing else in this section was off. The account that it had wrong is `99-0001-0003174-000`, by LG6 R88 too: its days of December add up to 8.044998 on the balance as it was posted, and to 8.045007 with what the rounding of November had taken off. Fineract posted 8.05, and the new core pays 8.05.) Every difference is within `AD5` and `AD6`. The interest on the tax that was withheld before is half a minor unit or more on 178 accounts, so `AD5` is no rare case: it is the main difference between the two cores. 63 accounts belong to customers with no tax data (`AD4`). Of the other 354 the tax is equal on 317 and differs by 0.01 on 37, on 2 of them with equal interest.
- **Ten accounts hold nothing and are posted interest of zero by Fineract** (LG6 R19), where the new core makes no interest payment (ADR 0009 point 21). R24 reads both as zero.
- **`Primitives` has one rounding mode**, half away from zero, and no code outside it may round (SK4). So the comparison rounds nothing: each rule is an inequality over amounts as they were booked (R26).
- **`Core.Ledger` takes a close request from any caller** (CL1), and `Core.Accounts` reads the proof runs. So `forward` needs no reference to `Core.Eod`, and `Migration` gets none.
- **The read of an account's holds gives the holds in place, and no released one** (CL5 R20). So a release that is asked a second time cannot be told from a hold that never came. R17 takes it as done, and R24 compares what is on hold at the end.
- **A parallel run of the migration bank is expected to take about 35 minutes**: 24 for the bookings in Fineract, at the 0.35 seconds for a step that LG4 R21 saw, 5 for its advances, 3 for the extract, and 3 for the new core. R32 measures it.

What the roadmap expected to differ, and what became of each:

| Expected by | Difference | Here |
|---|---|---|
| ADR 0009 point 42; LG6 R15 | Interest is rounded half away from zero, where Fineract rounds half to even. | `AD6`. |
| ADR 0009 point 42; LG5 R13 | The new core accrues every account at every close, where Fineract works an account's interest out when it is written to. | No difference of money on a payment date. Accrued interest between payments is not compared (R27). |
| ADR 0009 point 42; LG6 R18 | Fineract works out interest on a balance without the tax taken off. | `AD5`. |
| ADR 0009 point 42; LG6 R19 | Fineract posts interest of zero and books no tax that rounds to zero. | No difference: an amount of zero is the same as none (R24). |
| ADR 0009 point 42; LG6 R35 | Fineract makes a posting anew after a change behind it. | `AD1`, when the change lies behind a payment or before the migration. Within one month there is no difference: the new core's interest adjustment is part of the same payment (PE6 R12). |
| ADR 0009 point 42; LG6 R23 | The new core pays an account its interest before it is closed. | `AD2`. |
| LG6 R16 and R65 | Tax is rounded half away from zero, where Fineract rounds half to even. | `AD7`. |
| Row 19 | The opening accrued interest came with the decimal places of the currency. | `AD6`. |
| Not expected; LG6 R88 | Fineract works interest out on the interest of earlier months as it was before it was rounded, where the new core works it out on the balance. | `AD6`, since 2027-01-02. |
| Row 29 | The corporate accounts are paid interest by one core only. | `AD3`. |
| Row 20 | A customer without a good tax number is taxed at 45% by one core only. | `AD4`. |
| Row 21 | An account may become dormant in one core only. | `AD8`. |
| MG2, "leaves these to later items" | Accounts whose balance was taken from their transactions (`CR7`). | No difference, once `extend` has put them right (R11). |

## Rules

The words of LG3, LG4, MG6, MG4, MG2, MG9, MG5 and MG7 hold here: a plan, a step, a generator reference, a dated step, an input word, an advance, closed, the baseline, an impossible state, an extract, the manifest, the legacy side, the bank's side, a package, `D`, the business date of the load, a part, a stand-in tool, the local bank. Words added below.

- **A parallel run**, or **a run**, is one run of the script `parallel-run.sh`.
- **The first date** of a run is the day after `D`: the business date of the load. **The last date**, `L`, is the last business date that the run books and closes (R9). **The dates of the run** are those from the first to the last.
- **The payment date** of a run, `P`, is the first day of a calendar month among its dates (R9).
- **The business** of a run is the plans of its dates.
- **An account of the run** is an account that the package brings. Any other account is **not taken on**.
- **The legacy figures** are the file of R15.
- An account **leaves the run** at a step when the new core is asked nothing more for it and it is no longer compared (R18).
- **An allowed difference rule**, or **a rule** where the word cannot be mistaken, is one row of the table "The allowed difference rules" (R25). It **covers** an account, and it **explains** an account whose figure differs.
- `u` stands for one minor unit of an account's currency.
- **The parallel run report** is the file of R28.

### The command

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The script.** `parallel-run.sh` lies at the root of the repository, beside `mock-run.sh`, and is written for `bash`. What MG7 R1 says of that script holds for this one: it is a project of neither solution, it calls commands and holds no code of theirs, it finds the root by its own path, and it reads no configuration file. It calls the legacy tooling, for `plan` and `extend`; the migration tool, for `extract`, `figures`, `forward` and `compare`; `aspire`, for the secrets of the local run; `curl`, for two reads of `/alive`; and `jq`. What passes from the legacy tooling to the migration tool is still files: the plans (MG roadmap, principle 1). After cutover it is deleted with `legacy/`. | MG roadmap, closing demo, step 10, and principle 1; ADR 0001 points 47 and 48; MG7 R1 | Review; tests |
| R2 | **The command line.** `./parallel-run.sh <mock run> <folder> <last date> [from=<part>] [<input word>…]`. `<mock run>` is the folder of the mock run that loaded the local bank (MG7 R7). `<folder>` is the folder of the parallel run (R7). `<last date>` is `L`, written `yyyy-MM-dd`. `from=<part>` names the part that the run begins at (R4). The input words name the bank that Fineract holds (MG6 R3): `migration`, or none for the default bank. The script hands them to the legacy tooling as they are, and reads none of them. It exits with `0` when every part was carried out and the comparison passes; with `3` when every part was carried out, the report was written, and the comparison fails or a comparison of the core's own differed; with `1` when the run was refused before its first part, or a part stopped it; and with `2` when the arguments are wrong, in which case it read nothing, called nothing and wrote nothing. Wrong arguments are: fewer than three; a third that is no date; a `from=` that names no part, and one in any place but the fourth, that of a folder among them (MG7 R2). Standard error then has the usage, with the six names. | MG roadmap, closing demo, step 10; MG7 R2; MG6 R3 | Tests |
| R3 | **The parts.** A run has the six parts of the table "The parts" below, in its order, one at a time. The first four are the legacy bank's: they plan its business, write it to the legacy bank, and read that bank. The last two are the new core's: they write the same business to the local bank, and read it. The bank's side reads the plans, the package and the legacy figures, and nothing of Fineract's (MG roadmap, principle 3). The two cores are not carried on day by day in step: each has its own business date, and the legacy bank has closed every date of the run before the new core books the first (ADR 0003, "Alternatives considered"). | MG roadmap, item MG8 and principles 3 and 4 | Tests |
| R4 | **`from=<part>`, and a run that stopped.** With the word, the run begins at the part that is named and goes on to the last, with the files of the folder as they lie (MG7 R4). With none it begins at `plans`. The parts `legacy` and `forward` each go on where an earlier run of them stopped, because each reads how far its core has come (R12, R22). So a run that stopped at one of them is taken up by `from=legacy` or `from=forward` on the same folder. | MG7 R4; MG roadmap, principle 5 | Tests |
| R5 | **What a parallel run needs to find.** Before the first part, the script looks for what the table "What a parallel run needs to find" below lists, gathers every lack, writes one line for each to standard error, and exits with `1`. It does not ask whether Fineract is up, or which bank it holds: `extend` is refused by a Fineract that is not up, and by one that holds another bank than the input words name (LG3 R23; MG6 R5). It does not ask whether the core is the one that the mock run loaded: `forward` does (R16). | MG7 R5; MG roadmap, closing demo, step 10 | Tests; by hand |
| R6 | **What a parallel run starts from, and what it leaves.** It starts from the two banks as a mock run left them: a legacy bank whose business date is the first date, with nothing booked on it, and a local bank on the new core, in fast-forward, whose batch has ended, whose business date is the first date, and in which nothing was booked since. **It resets nothing and rebuilds nothing.** It calls no verb of the legacy tooling but `plan` and `extend`, and sends the local bank no request but the two reads of `/alive`. **Afterwards neither bank is what it was.** The legacy bank holds the business of the run, its impossible states are gone, and its business date is the day after `L`: it is no baseline, and a second mock run of it gives another package. The way back is `rebuild`, or the restore of a backup of the baseline. The local bank holds the same business, with `L` closed. The way back is a mock run. A second parallel run on the same two banks books nothing and compares again. It reaches no machine but this one (MG7 R6). | MG roadmap, principles 5 and 13, and closing demo, steps 10 and 11; MG7 R6; LG4 R20 | Tests; review |
| R7 | **The folder, the log and the times.** A run writes into the folder that it is given, by the table "The folder of a parallel run" below, into the two banks, and nowhere else. It only reads the folder of the mock run, and of that only `package/` and, before the first part, the result of `reconciliation.txt` (R5). What MG7 R7 says of a folder holds: a run with no `from=` takes a folder that does not exist or is empty; a run with `from=` takes one that holds every entry that a part of the run reads and no part of the run writes, and no entry that a part of the run writes, but for the log; the folder lies in no working tree of git; and the script deletes nothing and writes over nothing. The log is `parallel-run.log`, and MG7 R8 says what it holds and that no secret is written. The script builds the bank's solution before the first part, and that of the legacy tooling too when a part of the run calls it, runs every command without a build, and writes the lines `build`, `part <name> <exit status> <seconds>` and, last, `parallel-run passes`, `parallel-run fails` or `parallel-run stopped <part>`, as MG7 R15 says for a mock run. The folder holds the balance of every account and, in the extract, the name and the tax number of every customer. It is kept outside the repository, and handed to no one. | MG7 R7, R8 and R15; MG4 R27 | Tests |
| R8 | **What lets a run go on, and the exit status of the run.** The parts `plans`, `legacy`, `extract` and `figures` let the run go on with `0`, and stop it with any other status. `forward` lets it go on with `0` and with `3`: every date was booked and closed, and a comparison of the core's own differed after one of them (R21). With `3` the comparison is still made, so that the report says what the two cores hold. `compare` is the last part. The run exits with `0` when `forward` and `compare` both said `0`, with `3` when either said `3` and neither said anything else, and with `1` when a part stopped it. A run that is interrupted ends the part that is at work and exits with `1`. | MG roadmap, closing demo, step 10; MG7 R14 | Tests |

The parts (R3). "Reads" and "Writes" name entries of the folder of the parallel run, but for `package/`, which is the mock run's.

| Part | What it does | Reads | Writes |
|---|---|---|---|
| `plans` | Has the legacy tooling write the plan of each date of the run (R13). | | `plans/` |
| `legacy` | Has the legacy tooling book and advance each date of the run in Fineract (R10 to R12). | | |
| `extract` | Has the migration tool make an extract of the legacy bank, as at `L` (R14). | | `extract/` |
| `figures` | Has it write the legacy figures from that extract (R15). | `extract/`, `package/` | `legacy-figures.jsonl` |
| `forward` | Has it book the plans in the new core, have each date closed, and ask the core's own comparisons (R16 to R22). | `package/`, `plans/` | |
| `compare` | Has it compare the two cores, and write the report (R23 to R28). | `package/`, `plans/`, `legacy-figures.jsonl` | `parallel-run.txt` |

What a parallel run needs to find (R5). Every row is looked at, and every lack is listed.

| Of | It needs |
|---|---|
| The machine | `dotnet`, `aspire`, `curl`, `jq` and a `date` that takes `-d` on the `PATH`. |
| The folder of the mock run | It holds `package/`, with a `control.json` whose `asAt` is a date, and a `reconciliation.txt` with the line `result passes` (MG5 R34). A run after a mock run that failed would write a month of business into both banks, and could only end with a difference. |
| The last date | It is after `asAt`. Exactly one first day of a calendar month lies from the day after `asAt` to it (R9). |
| The folder | What R7 asks of it, for the part that the run begins at. |
| The local bank | `bank-api` answers `GET /alive` at port `14410`, and `bank-worker` at `14411`. |
| The secrets of the local run | `aspire secret get` gives a value for the password of the module login `mybank_core`. |
| The password of Fineract's user, when the part `extract` will run | The legacy tooling's password store gives it (MG7 R9). |

The folder of a parallel run (R7):

| Entry | Holds | Written by |
|---|---|---|
| `plans/` | One file for each date of the run, `<yyyy-MM-dd>.txt`: the text of the plan of that date (LG3 R18; MG6 R20). | `plans` |
| `extract/` | The second extract, as at `L`. It is an archive like the first (MG4 R28). | `extract` |
| `legacy-figures.jsonl` | The legacy figures (R15). | `figures` |
| `parallel-run.txt` | The parallel run report (R28). | `compare` |
| `parallel-run.log` | The log (R7). | The script |

### The dates, and the legacy bank's side

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **The dates of a run.** The first date is the day after `D`, which `asAt` of the package gives. Both cores have it as their business date when the run begins. The last date is the run's to be told. **Exactly one first day of a calendar month lies among the dates of a run**: the payment date `P`. Fineract dates the interest of a month that day (LG4 R10), and the new core pays it in the close of that day (PE2 R16 and R23). A run with no such date compares no interest, and one with two needs a rule that this spec does not have (`AD5` is written for the first payment after a migration). The script refuses both (R5), and so does the reader of R16, for whoever calls the verbs by hand. `P` may be the first date itself. For both banks that the tooling builds, `D` is 2026-12-05, `P` is 2027-01-01, and `L` is any day from 2027-01-01 to 2027-01-31. The closing demo takes 2027-01-04: thirty dates, three of them after the payment. No date of such a run is a 29 February. | MG roadmap, section 7, row 27, and closing demo, step 10; LG4 R10 and R17; PE2 R16 and R23 | Tests |
| R10 | **The verb `extend`** carries a legacy bank on from where it stands to a last business date: `dotnet run --project legacy/src/Tooling -- extend last=2027-01-04 migration`. It takes the word `last=<yyyy-MM-dd>`, which it needs, and input words (MG6 R3). It reaches Fineract as `book` does (LG3 R21). It reads `GET /businessdate`, for Fineract's business date `B`. It puts right the impossible states (R11). Then, for each date from `B` to `last` in order, it calls the two operations that `rebuild` calls for a date of the stretch: the booking of Fineract's business date (LG3 R21) and the advance of that date (LG4 R7). The advance of `last` is made with `calculate-interest`, and those before it without (MG4 R12 and R13), so the bank can be extracted as at `last`. It calls no `remove`, no `start`, no load, no `open` and no `corrupt`. It is `rebuild` without its beginning, for a bank that exists. It is refused, and writes nothing, when Fineract has no business date, and when `last` is before the day before `B`: Fineract is past that date. `last` may be 399 days after the input's first business date at most, as `rebuild`'s may (MG6 R4), and a `last` beyond that is a wrong argument. This adds to LG1 R19, LG4 R18 and MG6 R3. | MG roadmap, section 7, row 27; LG4 R7, R18 and R20; MG4 R13: "a parallel run before its second extract" | Tests; by hand |
| R11 | **`extend` puts the impossible states right first.** For an input with dirty data, when there is a date to book, it takes, before its first booking, the accounts that MG6 R26 chooses as at the date that Fineract closed last, in the order of the account numbers. For each that Fineract holds as active it sends `POST /savingsaccounts/{id}?command=calculateInterest`, with no body, with the id from the read of the account by its account number. Fineract then works the account's balance out again from its transactions (LG6 R83): a balance below zero, and one with a fraction of a minor unit, become what the transactions give. The request adds no transaction and no journal entry, and on an account whose balance is right it changes no balance (LG6 R84). So it is sent at every start of `extend` that has a date to book, and a second start changes nothing. A start that has none sends nothing: the request would bring the account's figure of interest to the open date, and an extract would then be refused (MG4 R14). It is sent to those accounts alone: for any other the request would only move a figure of interest that the last advance of the run works out again. **Why.** Fineract refuses a hold on an account whose written balance is below zero (LG6 R82), and `book` stops at a refusal (LG3 R28), so a bank that goes on with its impossible states stops at the first such hold. And after it both cores hold the same balance for these accounts: the new core was given what the transactions give (`CR7`; MG2 R26). An input without dirty data has no such account, and nothing is sent. This changes MG6 R29: `corrupt` is the last write to a baseline, and `extend` is what ends a baseline. | MG6 R26 and R29; LG6 R82 to R84; MG2 R26; MG roadmap, section 7, row 12 | Tests; by hand |
| R12 | **`extend` that stops, and a second one.** When an operation fails or is refused, `extend` calls none after it, exits with `1`, and says which operation it was and of which business date (LG4 R19). What it booked and advanced stays. The way on is the same `extend` again: it reads the business date that Fineract has now, the booking of that date books nothing twice (LG3 R29), and an advance that was made is not made again (LG4 R8). When `B` is the day after `last`, it sends nothing but its one read, and says that nothing was changed. It then cannot say whether the last advance was asked for the interest: an extract says so (MG4 R14). Its output is the lines of each operation, as they come, and a last line that names the bank by its four values, the date it began at, `last`, and the business date that Fineract then has. It takes no file and no environment variable (LG1 R20). | LG4 R8, R14 and R19; LG3 R28 and R29 | Tests |
| R13 | **The part `plans`.** For each date of the run, in order, the script runs `dotnet run --project legacy/src/Tooling -- plan <date> <input words>`, with standard output into `plans/<date>.txt`. `plan` asks nothing of Fineract (LG3 R20). The plan of a date follows from the input and the date alone (LG3 R1), so these files are the business that `extend` books in the part after: both are told the same input words, and `book` refuses a Fineract that holds another bank. The files are written before the legacy bank is written to, so a bank that the words do not name stops the run at `legacy`, with plans that nothing has read. | MG roadmap, section 7, row 27; LG3 R1, R18 and R20; MG6 R5 and R20 | Tests |
| R14 | **The parts `legacy` and `extract`.** `legacy`: `dotnet run --project legacy/src/Tooling -- extend last=<L> <input words>`. `extract`: `dotnet run --project src/Migration -- extract <folder>/extract`, with the settings that a mock run gives it (MG7 R9). The extract is refused unless Fineract is quiet and every active account's figure of interest is as at the date that it closed last (MG4 R10 and R14), which `extend` leaves. It is as at `L`: R23 holds the legacy figures, which name its date, to that. | MG4 R5 to R14; MG7 R9 | Tests |
| R15 | **The verb `figures`, and the legacy figures.** `dotnet run --project src/Migration -- figures <extract> <since> <file>` is a verb of the legacy side, in `Migration.Extract`, with no setting. It reads the extract by the one reader (MG2 R2), and `<since>`, a date before the date that the extract is as at. The script gives it `asAt` of the package, which it reads from `control.json` with `jq`: the verb reads no package. It writes `<file>`: text in UTF-8 with no byte order mark, each line one JSON object with no space between its parts, ended by a line feed, by the tables under "Routes and wire shapes". The first line is the heading: the form `1`, `since`, the date that the extract is as at, and the SHA-256 of the extract's manifest. Then one line for each account of the extract, whatever its state, in the ordinal order of the account numbers. A line says, in the bank's words: the account number; the currency; the state; the balance; the amount on hold; the tax that it withheld on or before `since`; and, for each date after `since` on which the account has an interest posting or a tax, that date with the interest and the tax. An undone transaction counts nowhere. The verb works out nothing else: it adds up, and it renames. An amount is written as an amount in a package (MG9, "Rules"). A balance or an amount on hold that is no whole number of minor units, and a state or a kind of transaction that the tables do not have, stop the verb, which names the account and writes no file. `<file>` must not exist, and lies in no extract, no package and no working tree of git (MG2 R3). The same extract and the same date give the same bytes. The file holds no name and no tax number. | MG roadmap, principles 3 and 4, and section 7, row 27; MG4 R19 and R28; MG2 R2 and R3 | Tests |

### The new core's side

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R16 | **The verb `forward`.** `dotnet run --project src/Migration -- forward <package> <plans>` is a verb of the bank's side. Its settings are those of MG5 R3 but for the migration transit accounts, which it does not read, and `Migration__SettlementAccounts__<currency>`: the GL account number of the settlement account of a currency, which is the other side of every deposit and withdrawal. One at least is needed, and with none, or with one that is no GL account number, the verb exits with `2`, as MG5 R3 has it for a migration transit account. The script gives `1010-NZD` and `1010-USD` (MG2 R32). It makes the start-up check (MG5 R4), reads the package by the reader of MG5 R5 to R7, and reads the plans: a folder that holds one file `<yyyy-MM-dd>.txt` for each date from the day after `asAt` to a last one, with none left out and no other entry, each line in a form of LG3 R18 or MG6 R20, and dates that R9 allows. `Migration` has one reader of plans, written from those tables: it shares no code with `legacy/`. A folder or a line that is not so is a refusal, with `1`, before anything is written. It is then refused unless the record of the batch says that the batch was begun with this package and has ended (MG5 R10 and R11), the core's business date is one of the dates of the run or the day after `L`, a settlement account is named for each currency of an account of the package, and each is a GL account of that currency with no subledger. It does not ask that nothing was booked since the load: the comparison finds business that is no plan's. | MG5 R2 to R7; MG1 R5, as the pattern; MG roadmap, principle 3 | Tests |
| R17 | **The business of a run in the new core.** `forward` goes through the steps of a plan in their order, and asks the new core for each what the table "What the new core is asked" below says, through the public interface of `Core.Accounts` and of `Core.Interest`, in the name `parallel-run`. A step on an account that is not taken on, and a step that names no account, is asked nothing. A step on an account that has left the run is asked nothing (R18). The posting reference of a deposit or a withdrawal is its generator reference, unchanged, and so is the request id of a hold, a block and a closing: each is unique in a bank (LG3 R17), so each is asked once however often the run is taken up (CL7 R13; CL5 R11). The stated reason of what the run places is `Parallel run: <generator reference>`. A dated step is booked with its own date as its value date (CL4 R2 and R8). A release names a hold by the hold's generator reference: `forward` reads the holds in place of the account (CL5 R20) and releases the one whose stated reason ends with that reference, which is how a hold of this run and a hold that was taken on both name it (MG2 R27). When no hold in place names it, nothing is asked: the release was made by an earlier start of the verb, or the hold never came, and the comparison of what is on hold tells the second (R24). | MG roadmap, section 7, rows 22 and 27; CL7 R13; CL5 R11, R12 and R20; CL4 R2 and R8; MG2 R27; LG3 R17 | Tests |
| R18 | **An account that leaves the run, and an account that is not taken on.** An account leaves the run at the first of its steps that one of two rules names. **`AD1`, history that is written anew.** The step is dated, or undoes a transaction, and its date, or the date of the transaction that it undoes, is before the first date of the run or before the first day of the calendar month of the business date on which the step is booked. A transaction whose generator reference no plan of the run holds was booked before the run. Fineract then makes an interest posting anew, or changes a balance of a day before the migration (LG6 R35). The new core makes nothing anew (ADR 0009 point 31) and takes no value date before the migration (ADR 0010 points 39 to 41). Nothing is asked of the new core for that step. **`AD2`, paid out and closed.** The step is a `close-paid`. It is carried out in the new core, in the new core's way (the table below), and the account leaves the run after it: the new core paid its interest first, and Fineract posted none (LG6 R23; ADR 0009 point 29). From the step on, no later step of the account is asked of the new core, and the comparison leaves the account out and names it (R25). Fineract goes on with the account as its plan says. **Not taken on**: an account that the package does not bring, because the legacy bank opened it after `D` or because a cleansing rule left it out. It was never in the run, and no rule names it. The report counts such accounts and their steps (R28). Which accounts leave a run, and where, follows from the plans and the package alone: `forward` and `compare` each work it out, by the same code. | MG roadmap, section 7, row 22, and item MG8; ADR 0009 points 29 and 31; ADR 0010 points 39 to 41; LG6 R23 and R35 | Tests |
| R19 | **Booking a date.** `forward` books the plan of the core's business date, and of no other date: it reads the business date, takes the plan of that date, and asks one step at a time, waiting for each answer. An answer that says the thing is done, now or by an earlier start, lets it go on: posted or already posted, placed or already placed, released or already released, changed or already so. A posting must have the plan's date as its booking date. "Try again later" is asked again after one second, ten times at most. **Any refusal stops the run**, with `1`: the verb names the step by its generator reference, with the reason, and asks nothing more. The plan never takes more than the planned available out of an account, and the new core's balance is never below the planned balance (LG3 R11), so a refusal for lack of money is a finding: the two cores no longer hold the same business. So is a refusal by a freeze or by a dormant state: the plan has no step for an account after its block, and a long unused account has none at all (MG6 R12 and R14). What was booked stays, and the same command goes on from there. | LG3 R11 and R24; MG6 R12 and R14; CL5 R16; MG roadmap, principle 8 | Tests |
| R20 | **Closing a date.** When every step of a date is booked, `forward` asks `Core.Ledger` for the close of that date, in the name `parallel-run` (CL1 R19), as the operator route does. Recorded, already requested and already closed let it go on. It then reads the business date every 500 milliseconds, through the `TimeProvider` that it is handed, until the core's business date is the next day and open, for 600 seconds at most. `bank-worker` carries out the close (CL1 R20; PE3 R17): the migration tool references no `Core.Eod`, runs no step of EOD, and closes no date. A close request that is refused, as a core on the real calendar refuses one that is not due (CL1 R19), and a date that is not closed within the limit, stop the run, with `1`: the message says that `bank-worker` has to be running and the core in fast-forward. | CL1 R19 and R20; PE3 R17; MG5 R1; ADR 0001 point 27 | Tests |
| R21 | **The core's own comparisons, after each close.** When a date has closed, `forward` reads three things, and writes what each says. The proof run that the close of that date recorded, which is the last one of that date (CL6 R12; PE3 R19 and R21): the books agree, or differ. The comparison of interest, as the books stand (PE2 R30): it agrees, or differs with the number of accounts. The tax report of the calendar month of that date, for each ledger currency (PE4 R21): the tax withheld is the tax in the GL, or the two differ by an amount. **A difference does not stop the verb.** It goes on to the last date, and exits with `3`. EOD makes neither of the last two, and MG8 adds no step to it: the user decided so (row 30). So during a parallel run every date is held by all three, and a difference is known by its date. That holds for a run that was stopped too: `forward` begins with the date that closed last (R22). | MG roadmap, section 7, row 30; PE2 R30; PE4 R21; CL6 R12; PE3 R19; MG5 R33, as the pattern | Tests |
| R22 | **What `forward` says, and a second one.** On standard output, one line each: `package` with the name of the package; `dates` with the first and the last date; `business-date` with the core's business date; for each date that it books, `booked <date> <asked> <found> <left out>`, with how many steps the core carried out in this start, how many it found done, and how many were asked nothing; then `closed <date> books <agrees or differs> interest <agrees or differs n> tax <currency> <agrees or differs amount>`, with the last three words once for each ledger currency; and last `forward ended`. It exits with `0`, or with `3` when a line said `differs`. On standard error it writes why it was refused or stopped. **A second `forward`** reads the business date and goes on from it. When that date is open and is not the first of the run, it first writes the line `closed` of the date before it, and that line counts for the exit status: the start that closed that date may have been stopped before it wrote the line, or may have written that something differs. It then books the plan of the business date again, finds done what is done, and carries on. When the business date is the day after `L`, it books nothing and says so, and exits as that line says: what the comparisons say of the whole run is then in the report (R28). While the business date is closing, the steps of EOD write, so it compares nothing before that close has come. It writes no name of a customer, no tax number and no stated reason. | MG5 R19 and R21; MG roadmap, principle 5 | Tests |

What the new core is asked (R17). "Nothing" means that no use case is called for the step.

| Step | The new core is asked |
|---|---|
| `deposit` | A credit of the account, of the step's amount, against the settlement account of its currency (CL7 R11 and R13). |
| `withdrawal` | A debit of the account, in the same way. |
| `hold` | A hold of the step's amount (CL5 R11). |
| `release` | The release of the hold that the step names (CL5 R12), found as R17 says. |
| `close` | A change of the account's state to `closed` (CL5 R17; PE2 R26). The account never held money. |
| `close-paid` | Its interest off the cycle (PE2 R25); then, when its balance is above zero, a debit of the whole balance against the settlement account, with the step's generator reference; then a change of its state to `closed`. The account then leaves the run (`AD2`). |
| `block` | An account freeze (CL5 R14): on debits for the word `debits`, and on all activity for `all` and for `credits`, as the mapping does (MG2 R27). |
| `undo` | A reversal of the posting whose posting reference is the generator reference that the step names, which `forward` reads by that reference (CL7 R16), with the step's own generator reference as the posting reference of the reversal. When R18 names the step, nothing. |
| A dated `deposit` or `withdrawal` | As above, with the step's date as the value date. When R18 names the step, nothing. |
| `open-customer`, `tax-number`, `change-rate` | Nothing: the step names no account. A changed rate holds for accounts that Fineract opens afterwards (LG6 R74), and none of those is taken on. |
| `open-account`, `apply-account`, `post-interest`, and any step on an account that is not taken on | Nothing. |

### The comparison

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R23 | **The verb `compare`.** `dotnet run --project src/Migration -- compare <package> <plans> <legacy figures> <file>` is a verb of the bank's side. Its settings are those of MG5 R3 but for the migration transit accounts, which it does not read, and it reads no settlement account. It looks at where `<file>` is to lie, as `reconcile` does (MG5 R34), and reads the package, the plans (R16) and the legacy figures. The legacy figures are held to their form: a heading, and lines with the members of their table in its order. It is refused, with `1`, unless: the `since` of the heading is `asAt` of the package, and its date as at is the last date of the plans; every account of the package has a line; the record of the batch says that the batch was begun with this package and has ended; and the core's business date is the day after `L`, so that every date of the run is closed and none after it. It then reads from the core, for each account of the package, its state, its balance and its amount on hold (CL5 R18), and its interest payments after `D`, each with its tax (PE2 R29; PE4 R20). It writes nothing to the core. Nothing is booked while it reads, unless an operator books: a parallel run asks for nothing after `forward`. | MG roadmap, item MG8; MG5 R25, as the pattern | Tests |
| R24 | **The figures that are compared**, for each account of the run that did not leave it. **The state**: `open`, `dormant` or `closed` in the new core, and `open` or `closed` in the legacy figures. **What is on hold.** **The interest and the tax of each date** after `D` on which either core paid the account interest or withheld tax. **The balance**, as at the close of `L`. Each is one amount or one word from each core. **An amount of zero is the same as none.** Fineract posts interest of zero to an account that earned nothing, and books no tax that rounds to zero (LG6 R16 and R19). The new core makes no interest payment of zero, and records a tax of zero without a posting (ADR 0009 point 21; PE4 R15). Neither moves any money, and the comparison is of money. So a date on which one core has a payment of zero and the other has none is a date on which both paid zero. An interest payment of the new core that was made off the cycle is compared by its date like any other. | MG roadmap, item MG8; LG6 R16, R19 and R65; ADR 0009 points 21 and 42 | Tests |
| R25 | **The allowed difference rules** are the eight of the table "The allowed difference rules" below, and the comparison knows no other way in which the two cores may differ. A rule has an id, `AD` and a number, which never changes and is never reused. It says which accounts it **covers**, by facts that the package, the plans or the legacy figures hold, and by the terms of the new core's products: a dormancy period, and a rate that the package does not name; why the two cores differ there, with the rule of each core that makes it so; and what it allows. Rules are of four sorts. A rule that **leaves out** names the step at which an account leaves the run (R18). A rule that holds a figure **to the new core's own rules** says that it is not held to the legacy bank's, because the legacy bank does not do the thing at all, or does it by another rate. The comparison then works out what the new core has to do, from the package, the plans and the terms of the product, and holds the figure to that, with a margin for its rounding. A rule with **a formula** gives a difference an expected amount, a margin, or both, over amounts that the two cores booked for that account. A rule of **state** allows one pair of states. A rule **explains** an account when it covers the account, the figure that it is about differs there, and that figure is held (R26): a figure that is different is explained by no rule. A rule that leaves out explains every account that it covers. `AD3` to `AD8` cover accounts that are compared, and none that left the run. | MG roadmap, principle 8 and section 7, row 28; LG6 R65; ADR 0009 point 42 | Tests; review |
| R26 | **How each figure is held.** `N` marks a figure of the new core and `F` one of the legacy bank. `I` is interest, `T` is tax, and `B` is the balance. **The state**: the two words are the same, unless `AD8` covers the account: then the new core has `dormant` and the legacy bank `open`, and no other pair is held. An account **has to be dormant** when the close of some date of the run finds it unused for the dormancy period of its product (PE5 R6). What counts is the day since which it is unused, as the package brings it, and each business date on which the run asks the new core for a credit or a debit of it, also one that a later step undoes (PE5 R7). The comparison works it out, and does not ask the core why an account is dormant. **What is on hold**: the two amounts are equal. No rule allows a difference. **Interest**, on the payment date `P`. For an account that `AD3` covers, `I_F` is zero and `|I_N − i| ≤ 0.5001 u`, where `i` is what the new core has to pay it: its opening accrued interest, and for each date from the first date of the run to the day before `P` its balance on that date times the rate of its product on that date, over 365 times 100. The balance of a date is the one that the package brings, with each credit and debit of the run from its value date on. What a later step undoes is left out, because the core makes the interest what it would have been without it (PE6 R12). The rate is the one that the new core says of the product, for the package names none. A product that pays by tiers has no such rate, and the verb is refused, with `1` and the product code. The payment is looked for whether either core made one or not. For any other account, `I_N` and `I_F` are equal, or `|I_N − I_F + e| ≤ m`, where `e` is `AD5`'s amount for the account and `m` is the margin of `AD6`. Interest on any other date of the run is equal, which for these banks means that there is none. **Tax**, on a date. For an account that `AD4` covers, `|T_N − q × I_N| ≤ ½ u`, where `q` is the rate of the table "The rate of RWT" below over 100, whatever `T_F` is: when `T_N` and `T_F` are equal and that does not hold, the tax is different. For an account that `AD3` covers, `T_N` is held in the same way, and `T_F` is zero. For any other account, `T_N` and `T_F` are equal, or `|(T_N − T_F) − c × (I_N − I_F)| ≤ 1 u`, where `c` is the rate of `AD7`. **The balance**: `B_N − B_F` is the sum, over the dates of the run, of `(I_N − T_N) − (I_F − T_F)`. Exactly: no rule allows a difference, and no margin. It is what shows that both cores booked the same business: a deposit that one core missed is a balance that no interest explains. The comparison rounds nothing: every amount in these inequalities was booked by a core, or is a product of such amounts and of rates that is compared as it is. An account is **equal** when every figure is the same in both cores, **explained** when at least one differs and each is held, and **different** otherwise. | MG roadmap, principles 7 and 8; SK4 R8, for the rounding | Tests |
| R27 | **What is not compared.** An account that left the run (`AD1`, `AD2`), and an account that is not taken on. Accrued interest as at `L`: Fineract's figure is rounded and counts by its own days (LG6 R21), and the payment on `P` has held every day before it. A freeze: a block that the run places moves no figure of R24. The customers: nothing of a customer changes in a run. The GL: each core's own proof holds its GL to its accounts (R21; LG5 R16), and the two charts differ by the accrued interest (MG5 R31). The order and the number of postings: the new core books a reversal as a posting, and Fineract marks a transaction (LG6 R33). The statement feed: no consumer is in a parallel run (CO4). | MG roadmap, item MG8 and section 6 | Review |
| R28 | **The parallel run report** is the file that `compare` writes: text in UTF-8 with no byte order mark, each line ended by a line feed, its fields separated by one space, with the kinds of line of the table "The lines of a parallel run report" below, in its order. It names the package and the legacy figures by their SHA-256. It says how many accounts were taken on, were compared, left the run and were not taken on, and how many steps the new core was asked and was not. It has one line for each rule, with the number of accounts that the rule covers, the number that it explains, and the largest amount among those: for `AD3` the largest `I_N`, for `AD4` the largest `T_N − T_F`, for `AD5` the largest `e`, written with eight decimal places at most, as the core keeps an amount that is not rounded to money, for `AD6` the largest `|I_N − I_F + e|`, and for `AD7` the largest `|(T_N − T_F) − c × (I_N − I_F)|`. It names each account that `AD1` or `AD2` leaves out, with the date and the generator reference of the step. It has one line for each figure of R24, with the number of accounts that are equal, explained and different in it, and one line for each figure that is different, with the account, the date, both amounts, and what was expected and allowed: the difference, the new core's amount less the legacy bank's, that the rules expect, and the margin about it. For a state the first is the word that the new core has to have, or `-` when the legacy bank says `notOpened`, and the second is `-`. For a figure that is held to the new core's own rules the first is what the new core has to pay or to withhold, less the legacy bank's amount. It then says what the core's own comparisons say as the books stand at the end, as the reconciliation report does (MG5 R33): the subledger against the GL, the interest, and the tax report of each calendar month of the run for each ledger currency. Its last line is `result passes`, when no figure of any account is different and each of the core's comparisons agrees, or `result fails`. `compare` exits with `0` or with `3` accordingly. The report holds no time, no path, no name of a customer and no tax number: the same package, plans, legacy figures and core give the same bytes. | MG roadmap, closing demo, step 10; MG5 R33 and R34 | Tests |
| R29 | **A difference that no rule explains fails the run, and is a rule or a defect.** The list of R25 was written before any parallel run was made, from the rules of LG6 and of PE and from the calculation under "What was found". The first runs may find a difference that it does not have. Each such difference is looked into until its reason is one rule of Fineract's and one of the new core's, both cited. It then becomes a rule with the next number, by a change to this spec, or it is a defect, of the new core, of the migration or of this tool, and is put right. No margin is widened to make a run pass, and no account is left out by hand. A difference in Fineract that no rule of LG6 has is a rule of LG6 first, with its check or as seen by hand (LG6 R8). | MG roadmap, principle 8 and section 7, row 28; LG6 R8 | By hand; review |

The allowed difference rules (R25). `P` is the payment date, and `n` the number of days from the first date of the run to the day before `P`: the days that the new core accrued for that payment. `r` is the rate of the account's product in percent a year, and `k` the number of first days of a month after the day on which the legacy bank opened the account, up to `D`: how often it posted interest to the account before the run.

| Id | Covers | Why the cores differ | Allows |
|---|---|---|---|
| `AD1` | An account with a step that writes history anew (R18). | Fineract makes an interest posting anew, and takes a date before the migration (LG6 R35). The new core makes nothing anew and has no such day (ADR 0009 point 31; ADR 0010 point 41). | Leaves out, from that step. |
| `AD2` | An account that a `close-paid` step closes in the run. | The new core pays an account its interest before it is closed (ADR 0009 point 29). Fineract closes it and posts none (LG6 R23). | Leaves out, after that step. |
| `AD3` | An account under a product for which the package names no rate: `CNZD` and `CUSD` (MG9 R14). | The legacy bank pays such an account no interest. The new core pays it, and withholds tax (MG roadmap, section 7, row 29; PE4 R31). | `I_N` is held to the balance of each day and the rate of the product, with a margin of 0.5001 `u`: half a minor unit for the one rounding of the payment, and what the days round, as in `AD6`. `T_N` is held to the customer's rate of RWT (R26), with a margin of ½ `u`. `I_F` and `T_F` are zero. |
| `AD4` | An account whose customer the package gives no tax data (`CR10`), and that `AD3` does not cover. | The legacy bank withholds at its one rate from everybody (LG2 R6). The new core has nothing of such a customer, and the tax rule says what that means (PE4 R10; MG2 R23). | `T_N` is held to the new core's own rate, and not to `T_F`: 45% of `I_N`, with a margin of ½ `u`. |
| `AD5` | An account from which the legacy bank withheld tax on or before `D`. | Fineract works out interest on a balance from which no withheld tax was taken off (LG6 R18). The new core works it out on the balance (ADR 0009 point 8). The opening accrued interest is Fineract's own figure, so the two differ for the days after `D` only. | `I_F − I_N` is expected to be `e`: the tax withheld on or before `D`, times the rate of the account's product, times `n`, over 365 times 100. |
| `AD6` | Every account under a product for which the package names a rate. | Each core rounds the interest of the month once, Fineract half to even and the new core half away from zero (LG6 R15; ADR 0004 point 23): half a minor unit each. The new core's sum begins with Fineract's figure as at `D`, which was rounded to the decimal places of the currency (ADR 0010 point 31): half a minor unit more. And the new core rounds each day's interest to eight decimal places (PE2 R15): less than a ten-thousandth of a minor unit in a month, in a currency with two decimal places. Fineract works interest out on the interest of earlier months as it was before it was rounded, and the new core on the balance that the package brought, which has it as it was posted (LG6 R88; ADR 0009 point 8): half a minor unit at most for each of the `k` postings, on which one core pays interest for the `n` days and the other does not. | A margin of `1.5001 + k × r × n / 73000` `u` about what `AD5` expects. |
| `AD7` | An account whose customer the package gives a chosen rate (MG2 R23), and that `AD3` does not cover. | Each core takes that rate of its own interest and rounds once, Fineract half to even and the new core half away from zero (LG6 R16; PE4 R11). | `T_N − T_F` is expected to be `c` times `I_N − I_F`, with a margin of 1 `u`. `c` is the chosen rate over 100. |
| `AD8` | An account that has to be dormant by the last date of the run (R26), and is `open` in the legacy figures. | The new core makes an account dormant that no customer has used for the dormancy period of its product (PE5 R6; ADR 0010 point 38). The legacy bank tracks no dormancy (LG2 R8). A dormant account goes on earning interest (glossary, "Dormant account"). | `dormant` in the new core and `open` in the legacy bank, and nothing else: an account that has to be dormant and is not is different, and so is one that is dormant and does not have to be. |

The rate of RWT (R26): the first row that a customer of the package is in. They are the rates of PE4 R10, and the comparison has them in a table of its own. It does not ask the tax rule that the core is composed with: for a tax that the legacy bank does not give, that would be to hold the core to itself.

| Customer | `q` in percent |
|---|---|
| Is exempt, by its tax data | 0 |
| Has no tax data, or tax data with no tax number | 45 |
| Chose a rate | That rate |
| Is a person | 33 |
| Is an organisation | 28 |

An account that no rule covers in a figure has that figure equal, to the minor unit, or the run fails.

### Fineract, the closing demo, tests and documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R30 | **A year of 366 days.** LG6 gets one rule, R87, in the form of LG6 R1 to R8, with a behaviour check on a check account (LG6 R4). The check opens a customer and an account that are dated 2024-02-01, on a product that pays 3.65%, deposits 10,000.00 with that date, and asks for `postInterest`. Its dates lie outside those of LG6 R3, as those of the check of LG6 R75 do. Fineract then posts every month since, February 2024 among them. At 3.65% a day of 10,000.00 is 1.00 when every day is one of 365, so February 2024, with its 29 days, is 29.00. It is 28.92 when a day of a year of 366 days is one of 366. **29.00 was seen**, on 2027-01-01, in the first step of the build, as this spec had expected: the products of the legacy bank say 365 days in a year (LG2 R8), and the new core counts every day as one of 365 too (PE1 R14). So the two cores do not differ there, and a run across a 29 February needs no ninth rule. No date of a run of MG is one (R9). This is what LG2, LG4, LG6, MG6 and ADR 0009 left to MG8. | MG roadmap, item MG8; LG2 and LG6, "What these rules do not see"; ADR 0009, Consequences; LG6 R1 to R8 and R75; PE1 R14 | Behaviour checks |
| R31 | **Tests.** No automated test needs a Fineract (MG roadmap, principle 11). `extend` is tested in `Tooling.Tests`, against the tooling's own stand-in. `figures` is tested in `Migration.Extract.Tests`, from extracts that the tests make. The reader of plans, the business of a run, `forward` and `compare` are tested in `Migration.Tests`: the reader and the rules by tests of the domain with no database, and the two verbs against a test database into which a small bank was taken on (MG3 R33), with plans that the tests write. A test closes a date by the fixture of `Testing` that closes dates by runs (PE3 R29), in the place of the wait of R20, so `Migration.Tests` references `Core.Eod` and `Migration` does not. Every test that books ends with the checks of the books (MG roadmap, principle 9). The script is tested as `mock-run.sh` is, with stand-in tools for `dotnet`, `aspire` and `curl` (MG7 R18). **There is no legacy-bank check of a parallel run.** It would write a month of business into the legacy bank of whoever runs it, take half an hour, and leave no baseline. R32 shows it by hand. | MG roadmap, principles 9 and 11; MG7 R18 and R19; MG3 R33; PE3 R29 | Tests |
| R32 | **Shown by hand, and measured.** When the verbs and the script are built, a parallel run is made of each baseline to 2027-01-04, the default bank first (MG roadmap, section 7, row 4), each after a mock run of that baseline. For each: what the run exits with; the counts of the report; and the times of the parts. For the migration bank the counts are set against "What was found": 2 accounts left out, 6 that `AD3` covers, 63 that `AD4` covers, and interest that is equal on about 197 accounts. Those figures came from a calculation that stood in for both cores, and may be off by a few accounts: where the report differs from them and every account is equal or explained, the text of "What was found" is corrected, and nothing else. A figure that is different is dealt with as R29 says, before MG8 lands. The run, its report and its times are written into rows 27 and 28 of section 7 of the roadmap and into the guide. Then the legacy bank is brought back to its baseline, by a restore. **Done on 2027-01-01**: both runs exit with `0`, and no figure of any account is different. For the migration bank the counts are those of "What was found", but for one account whose interest is equal. What both reports say is in row 28 of section 7 of the roadmap. | MG roadmap, section 7, rows 4, 27 and 28; MG7 R20, as the pattern | By hand |
| R33 | **The guide of the closing demo** gets its step 10: that a parallel run follows a mock run that passed, with nothing booked in either bank between them, so step 9, which closes a date, is shown after it or on another mock run; the command; what each part does and how long it takes; how the report is read, rule by rule; what is done when a part stops; and that the legacy bank is restored afterwards, before step 11. Steps 9 and 11 say which of them need a new mock run. | MG7 R21; MG roadmap, closing demo, steps 9 to 11 | Review |
| R34 | **Documents.** [../guides/migration-tool.md](../guides/migration-tool.md) gets the three verbs and a section on the parallel run: what it needs, the parts, the folder, the exit statuses, the rules in one table, and the way back for each bank. `legacy/README.md` gets the verb `extend`, that it ends a baseline, and the time that it took. [../guides/build-and-test.md](../guides/build-and-test.md) says that a change to the script runs `Migration.Tests`. The other documents change as the table at the end of this spec says. | MG roadmap, section 9 | Review |

What these rules do not see:

- **Whether Fineract is right.** A run shows that the two cores agree, but for differences that are written down. Where they agree, both may be wrong in the same way. The new core is held from outside by PE's closing demo, against a hand calculation.
- **An account that left the run.** Nothing of it is compared after its step. The migration bank has two in thirty dates. A bank in which many accounts rewrite history would be compared in little.
- **A difference that came and went**, in a `forward` that was started more than once. Each start says what the close before it left, and what each close of its own left. A difference that an earlier start wrote, and that was gone at the close that the last start begins with, is in `parallel-run.log` alone, and the exit status of the last start does not know it. What is still there is found by every comparison after it.
- **Accounts that are opened after the migration.** The legacy bank opens 157 in the run, and the new core none (R18). How a new account of the new core behaves is PE's to show.
- **Three kinds of step that no account of a real run had.** In the two parallel runs of the baselines, each `close-paid`, each `block` and each dated step within the calendar month was of an account that the legacy bank opened after the migration, so `forward` booked none of them. The rule `AD2`, a freeze that the run places, and interest on a value date that lies back within the month are held by tests against the new core alone, and no comparison with Fineract has covered them.
- **A hold that never came and a release that was asked twice** look the same to `forward` (R17). The comparison of what is on hold finds the first at the end, and not on its date.
- **A difference that two rules hide together.** A margin of one and a half minor units is wide beside an interest of a few cents. The balance is held exactly to the interest and the tax, so business cannot hide there. An error of one minor unit in how a core works out interest can.
- **Whether the rate of a corporate product is the right one.** The package names none, so `AD3` takes the rate that the new core says of its product. An account that was paid by another rate than its product has is found, and a product that was opened with a wrong rate is not.
- **Whether a rate of RWT is the law's.** The comparison has the rates of PE4 R10 in a table of its own (R26). When both are wrong in the same way, or the law changes one and neither is changed, nothing here says so.
- **A run that begins on a first day of a month, or ends on one.** R9 allows both, and the formula of `AD5` holds with `n` as zero. Neither was worked out.
- **A second payment date.** The legacy balance then differs from the new core's by what the first payment differed by, and interest follows. R9 refuses such a run.
- **An operator who books during a run.** Business in one core alone is a balance that differs, and the report names the account. Nothing keeps an operator out.
- **Two parallel runs at once.** Each books the same references, and the cores answer the second as done. Their reports are of one state. There is no lock.
- **A legacy bank that was written to between the mock run and the parallel run.** `extend` books on whatever Fineract holds. The extract of the mock run is then no longer what Fineract held, and balances differ.
- **How long a run of a large bank takes.** Fineract sets the speed: about a third of a second for a step.

## Domain types

In `Migration`, all its own. None is a type of `Core.*`, and none is shared with `legacy/` or with `Migration.Extract`.

| Type | What it is | What it keeps |
|---|---|---|
| A step of a plan | Its generator reference, its kind, and what its kind needs: an account number, an amount with its currency, a date of its own, the reference that it names. | It is read from one line in a form of LG3 R18 or MG6 R20, and a line in no such form gives none. The name of a person and a tax number are read over and not kept. |
| The plans of a run | The steps of each date, from the first date to the last. | The dates are consecutive from the day after `asAt`, and exactly one is a first day of a month (R9). |
| The business of a run | For each step: what the new core is asked, or that it is asked nothing, with the reason: not taken on, no account, left the run. For each account of the run: whether it left, at which step and by which rule. | It follows from the plans and the package alone (R18). An account leaves once, and nothing is asked for it afterwards. |
| The legacy figures | The heading, and the line of each account. | The form of R15. Amounts are exact decimals. |
| An allowed difference rule | Its id, its sort, and whether it covers an account. | The eight of R25. The ids are never reused. |
| The outcome of an account | For each figure of R24: both values, what was expected and allowed, and whether it is equal, explained or different. | R26. Nothing is rounded. |

In `Migration.Extract`: the figures of one account, added up from the records of an extract (R15). In `Tooling`: nothing new but the verb `extend`, which calls operations that exist.

## Routes and wire shapes

No route of the bank is added or changed. `extend` sends Fineract one kind of request that the tooling already sends in an advance (LG4 R7): `POST /savingsaccounts/{id}?command=calculateInterest`, with no body, answered with the status `200`. It finds the id by `GET /savingsaccounts/external-id/{account number}`.

The heading of the legacy figures (R15), one line:

```
{"form":1,"since":"2026-12-05","asAt":"2027-01-04","extract":"<64 hexadecimal digits>"}
```

The line of an account, with its members in this order:

| Member | From the extract | Form |
|---|---|---|
| `accountNumber` | `externalId` of the account. | Text. |
| `currency` | `currency`. | Text. |
| `state` | `status`: `open` for `savingsAccountStatusType.active`, `closed` for `savingsAccountStatusType.closed`, and `notOpened` for `savingsAccountStatusType.submitted.and.pending.approval`. | Text. |
| `balance` | `accountBalance`. | Amount. |
| `onHold` | `savingsAmountOnHold`, and zero when it is `null`. | Amount. |
| `taxWithheldBefore` | The sum of the account's transactions of the type `withholdTax` that are not reversed and whose `date` is on or before `since`. | Amount. |
| `payments` | For each `date` after `since` on which the account has a transaction of the type `interestPosting` or `withholdTax` that is not reversed, in the order of the dates: `date`, `interest` and `tax`, each the sum of that type on that date. | A list of objects. Empty when there is none. |

```
{"accountNumber":"99-0001-0000037-000","currency":"NZD","state":"open","balance":"5310.42","onHold":"0","taxWithheldBefore":"0.93","payments":[{"date":"2027-01-01","interest":"14.77","tax":"2.58"}]}
```

The amounts of this line are made up.

The lines of a parallel run report (R28), in their order. `<n>` is a count and `<a>` an amount.

| Line | Says |
|---|---|
| `parallel-run 1` | The form of the report. |
| `package <SHA-256>` | The name of the package. |
| `legacy-figures <SHA-256>` | The SHA-256 of the file of the legacy figures. |
| `dates <first> <last> <payment date>` | The dates of the run. |
| `accounts <taken on> <compared> <left out> <not taken on>` | Four counts of accounts. The last is of accounts that a step of the plans names and the package does not bring. |
| `steps <asked> <asked nothing>` | Two counts of steps of the plans. |
| `rule AD<k> <covers> <explains> <largest>` | One line for each rule, in the order of the ids, also for one that covers no account. `AD1`, `AD2` and `AD8` have `-` for the amount. |
| `left-out AD<k> <account number> <date> <generator reference>` | One line for each account that left the run, in the order of the account numbers. |
| `figure <state, on-hold, interest, tax or balance> <equal> <explained> <different>` | Five lines, each with three counts of accounts. |
| `different <account number> <figure> <date or -> <new core> <legacy> <expected> <allowed>` | One line for each figure of an account that is different, in the order of the account numbers and then of the figures. |
| `core subledger <agrees or differs n>` | The comparison of the subledger with the GL (CL6 R7). |
| `core interest <agrees or differs n>` | The comparison of interest (PE2 R30). |
| `core tax <currency> <yyyy-MM> <agrees or differs a>` | The tax report of each calendar month of the run, for each ledger currency (PE4 R21). |
| `result <passes or fails>` | The last line. |

## Test list

The R of each heading is the rule that the tests hold. The tests of `extend` are in `Tooling.Tests`, those of `figures` in `Migration.Extract.Tests`, and all others in `Migration.Tests`.

### R1 to R8, R13, R14 The script

With stand-in tools, a folder of a mock run that the test makes, and a folder of its own for the parallel run (MG7 R18).

- With two arguments; with `yesterday` as the last date; with `from=transform`: each exits with `2`, standard error has the usage and the six names, and no stand-in was called.
- A run to 2027-01-04 with the word `migration`, in which every stand-in exits with `0`: the calls are, in this order, the build of both solutions; thirty calls of `plan`, for 2026-12-06 to 2027-01-04, each with `migration`; `extend last=2027-01-04 migration`; `extract`; `figures` with the folder `extract`, `2026-12-05` and `legacy-figures.jsonl`; `forward` with the mock run's `package` and the folder `plans`; and `compare` with those two, `legacy-figures.jsonl` and `parallel-run.txt`. The script exits with `0`, and its last line is `parallel-run passes`.
- `plans/` holds thirty files, each with what the stand-in wrote to standard output for its date.
- With no input word, `plan` and `extend` are called with none.
- **Settings.** `forward` is given `ConnectionStrings__Core`, `Bank__TimeZone`, `Migration__SettlementAccounts__NZD` as `1010-NZD` and `Migration__SettlementAccounts__USD` as `1010-USD`. `compare` is given the first two. Neither is given `ConnectionStrings__Owner` or `ConnectionStrings__Admin`, also when the environment of the script has them. Only `extract` is given a `Fineract__` variable, and each of the four has the value of the local legacy bank, also when the environment of the script has another.
- **What a run needs to find.** Each of these, alone, exits with `1`, names what it lacks, and calls no `dotnet`: a mock run's folder with no `reconciliation.txt`; a last date of `2026-12-05`; a last date of `2026-12-20`, with no first day of a month; a last date of `2027-02-01`, with two; no `bank-worker` on `/alive`; no secret of the core's password. With two lacks: two lines.
- **The folder.** A folder that holds a file, with no `from=`: refused. `from=forward` with `plans/` and `legacy-figures.jsonl`: the run begins at `forward`, and the legacy tooling's solution is not built. `from=forward` with `plans/` alone: refused, because `compare` reads the legacy figures. `from=forward` beside a `parallel-run.txt`: refused. `from=legacy` with `plans/`: taken. Nothing that the folder held is deleted or written over.
- **What lets a run go on.** `extend` exits with `1`: `parallel-run stopped legacy`, `1`, and `extract` was not called. `forward` with `3` and `compare` with `0`: `parallel-run fails`, `3`. `forward` with `0` and `compare` with `3`: `3`. `forward` with `1`: `compare` is not called. `compare` with `1`: `parallel-run stopped compare`, `1`.
- The log has the `run` line, six lines `== <part>`, the line `build`, six `part` lines and the last line, and no secret that the test made up.
- No call of the run names a host other than `127.0.0.1`, and the legacy tooling is called with `plan` and `extend` alone.

### R10 to R12 `extend`

- With no `last=`; with `last=` given twice; with a `last` 400 days after the first business date: `2`, and nothing was asked of Fineract.
- A stand-in whose business date is 2026-12-06, and `last=2026-12-08`: the bookings and the advances of the three dates, in order, and only the advance of 2026-12-08 sends `calculateInterest` to every active account.
- **The impossible states first.** For the migration bank: before the first booking, one `calculateInterest` for each account that `dirt` names under `below-zero` or `fraction` as at 2026-12-05 and that the stand-in holds as active, in the order of the account numbers, and for no other account. For the default bank: none.
- A business date of 2026-12-09 and `last=2026-12-08`: nothing is booked or advanced, no `calculateInterest` is sent, and the verb says that nothing was changed. `last=2026-12-07`: refused, with both dates.
- A Fineract with no business date: refused.
- A booking that is refused on the second date: `1`, the date is named, the third date is not touched. The same command again goes on at the second date.
- A Fineract that holds another bank than the words name: the first booking is refused (LG3 R23), and the requests of R11 changed no transaction.

### R15 `figures`

- An extract as at 2027-01-04 and `since` 2026-12-05: the heading has both dates and the SHA-256 of the manifest. An account with an interest posting of 14.77 and a tax of 2.58 dated 2027-01-01, and a tax of 0.93 dated 2026-12-01: `taxWithheldBefore` is `0.93`, and `payments` has the one date.
- An interest posting of zero with no tax: a payment with `interest` `0` and `tax` `0`.
- A reversed interest posting and its reversed tax, beside the ones that were made anew with the same date: the sums are of the new ones alone.
- A closed account and one that was never approved: `closed` and `notOpened`. An account with no interest posting and no tax after `since`: an empty list.
- A balance of `4919.204000`: the verb stops, names the account, and writes no file.
- `since` on the date that the extract is as at, and after it: `1`, with both dates, and no file. A `since` that is no date: `2`, and nothing was read.
- A file that exists; a file in the folder of the extract: refused.
- Two runs give the same bytes. The file holds no member of a customer.

### R9, R16 The reader of plans

- One line of each form of LG3 R18 and of MG6 R20 gives its step. A line with a word too many, a generator reference in another form, and an amount with three decimal places in `NZD` give none.
- A folder that lacks the file of one date, one with a file of another name, and one whose first date is not the day after `asAt`: refused.
- Plans from 2026-12-06 to 2026-12-20, and to 2027-02-01: refused. To 2027-01-01 and to 2027-01-31: taken. Plans that begin on 2027-01-01, for a package as at 2026-12-31: taken, and `n` is zero.

### R17, R18 The business of a run

- A deposit on an account of the package: a credit. On an account that the package does not bring: nothing, `not taken on`.
- `open-customer`, `tax-number` and `change-rate`: nothing.
- **`AD1`.** An `undo` on 2026-12-06 of a reference of 2026-12-03: the account leaves the run there, and its deposit of 2026-12-09 is asked nothing. A deposit on 2026-12-20 that is dated 2026-11-28: the same. An `undo` on 2026-12-13 of a deposit of 2026-12-09: a reversal, and the account stays. An `undo` on 2027-01-02 of a deposit of 2026-12-30: the account leaves. A deposit on 2026-12-20 dated 2026-12-10: a credit with that value date. An `undo` of a dated deposit is judged by the deposit's own date.
- **`AD2`.** A `close-paid`: the three requests, and the account has left after it. A `post-interest` afterwards: nothing.
- `block credits`: a freeze on all activity.
- The same plans and package give the same business, whatever the core holds.

### R16, R19 to R22 `forward`

Against a test database with a small bank taken on as at 2026-12-30, so that plans of three dates, from 2026-12-31 to 2027-01-02, have the one first day of a month that R9 asks for.

- A core whose batch has not ended; a core whose business date is two days after the last plan; no settlement account for `USD`; a settlement account that has a subledger: each is refused with `1`, and nothing was booked.
- Plans of three dates with a deposit, a withdrawal, a hold and its release: each is there once, with the generator reference as its posting reference or request id, asked by `parallel-run`, on the date of its plan. The three dates are closed. The lines `booked` and `closed` are as R22 says.
- **A hold that was taken on** is released by a `release` that names its reference. A second `forward` on a date on which it was released asks nothing for it.
- **Taken up again.** A `forward` that is stopped after the second step of a date, and started again: the date holds each step once, `found` counts two, and the books are those of a run that never stopped.
- **A refusal.** A withdrawal above the balance: `1`, the step is named, and the next step was not asked.
- **A close that does not come**, with a closer that never closes and a clock that the test moves: `1` after 600 seconds, and the message names `bank-worker`.
- **The core's own comparisons.** A clean run: `books agrees`, `interest agrees` and `tax NZD agrees` after each close, and `0`. With a balance row that a test changed behind the core's back: `books differs` on that date, the later dates are still booked, and `3`.
- A business date that is the day after the last plan: the line `closed` of the last date, nothing is booked, and `0`; or `3`, when that line says `differs`.
- **A start after a close that nobody compared.** A `forward` that is stopped when the first date has closed, and whose proof run found a difference that was put right since: the next start writes that line first, goes on, and exits with `3`. A proof run that an operator asked for on the later date changes nothing. A start while a date is closing writes no such line.
- A `close` of an account that holds nothing: its state is `closed`. A `close-paid` of an account that has accrued: an interest payment off the cycle, a debit of what it then holds, and `closed`.
- An `undo` in the month: a reversal, and after the close of that date an interest adjustment for the days between (PE6 R9 to R12).
- No output holds a name or a tax number.

### R23 to R28 `compare`

The rules are tested on figures that the tests give, with no database. `u` is 0.01.

- **Equal.** The same state, amount on hold, interest, tax and balance: equal, and no rule explains the account.
- **`AD5` and `AD6`.** Tax withheld before of 100.00, a rate of 3.65 and `n` of 26: `e` is 0.26. `I_F` 10.00 and `I_N` 9.74: explained. `I_N` 9.73 and 9.75: explained. `I_N` 9.72 and 9.76: different, with `expected` and `allowed` in the line. With no tax withheld before, `I_N` 10.01: explained, and 10.02: different. That account was opened in December 2026, and `k` is zero. With 2.00 withheld before, `I_F` 10.00 and `I_N` 10.01, the two are 0.0152 from what is expected: explained for an account that was opened on 2025-03-11, whose 21 postings make the margin 0.015274, and different for one of 2026-11-01, whose margin is 0.015014.
- **`AD7`.** A chosen rate of 17.5, `I` 31.00 in both, `T_F` 5.42 and `T_N` 5.43: explained. `T_N` 5.44: different. `I_N` 30.98 and `I_F` 31.00, `T_N` 5.42 and `T_F` 5.42: equal in tax.
- **The balance.** `I_N − T_N` less `I_F − T_F` is −0.02, and `B_N − B_F` is −0.02: held. −0.01: different, whatever the rules say of the interest.
- **`AD3`.** A corporate account that the new core has to pay 560.0012, with `I_N` 560.00, `T_N` 156.80, no payment in the legacy figures, and a balance that is 403.20 higher: explained. With a legacy payment of 1.00: different. When it has to pay 560.005001: explained, and 560.005002 or 559.99: different. `T_N` 156.81 or zero: different. No payment in either core: different, and equal when 0.005 had to be paid.
- **What the new core has to pay**, in a run from 2026-12-06 to 2027-01-04: 10,000.00 at 3.65% earns 26.00. With 1,000.00 from 2026-12-10 and 5,000.00 less from 2026-12-30: 27.20. What comes on 2027-01-01 or later adds nothing. A rate that changes on 2026-12-16 counts from that date. A deposit that is undone counts nowhere, and a dated one from its own date.
- **Against a test database**: an account under a corporate product with a deposit in the run passes. With the deposit taken out of the plans it is different. A corporate product that pays by tiers: refused.
- **`AD4`.** A customer with no tax data, `I` 10.00 in both, `T_F` 1.75 and `T_N` 4.50, and a balance that is 2.75 lower: explained. `T_N` 4.49, 4.51 and zero: different. So is 1.75, which is equal to `T_F`. `I` 10.10: 4.55 and 4.54 are explained, and 4.56 is different. `I` 0.01 and no tax in either core: equal.
- **The rate of RWT.** Each row of its table gives its rate, for a person and for an organisation.
- **Zero is none.** A legacy payment of zero and no payment of the new core: equal.
- **`AD8`.** For an account that has to be dormant, `dormant` and `open`: explained, and `open` and `open`: different, with `dormant` as the word that was expected. For one that does not have to be, `dormant` and `open`: different. `closed` and `open`: different. `closed` and `closed`: equal, whether it was due or not.
- **Has to be dormant**, in a run from 2026-12-06 to 2027-01-04 and with a period of 365 days: unused since 2025-03-11, and since 2026-01-04: yes. Since 2026-01-05: no. Since 2025-12-20 with a use on 2026-12-20: no, and with one on 2026-12-21: yes. Since 2025-03-11 with a use on 2026-12-06, before the first close: no. A product with no period: no.
- **On hold.** 50.00 and zero: different, and no rule explains it.
- An interest payment of the new core on 2026-12-15 and none in the legacy figures: different.
- **The report**, against a test database after a `forward`: the lines in their order; a line `rule` for each of the eight; `left-out` for an account that `AD1` named; the three `core` lines; `result passes`, and `0`. With one balance changed in the legacy figures: one line `different`, `result fails`, and `3`. Two runs give the same bytes.
- **Refused**: legacy figures whose `since` is another date than `asAt`; an account of the package with no line; a core whose business date is the last date and not the day after; a file that exists.

### R30 The behaviour check of LG6

- The check of R87, as the rule has it. It runs when the two variables of LG6 R2 say so.

### R29, R32 to R34

No automated test. They are shown by hand, in the last step of the build:

1. The default bank is restored or rebuilt. The local bank is started with `--newcore`. A mock run exits with `0`.
2. `./parallel-run.sh <mock run> <folder> 2027-01-04` exits with `0` or `3`. The report is read. The times are noted.
3. The legacy bank is restored to the baseline of the migration bank. A mock run, and then `./parallel-run.sh <mock run> <folder> 2027-01-04 migration`.
4. The counts of the report are set against "What was found" (R32). Each figure that is different is dealt with as R29 says.
5. `extend` was seen to send its requests of R11 for the nine accounts, and the booking of 2026-12-15 was not refused.
6. A second `./parallel-run.sh`, with a new folder and `from=forward` on a copy of the files that it reads: nothing is booked, and the report is the same, byte for byte.
7. The legacy bank is restored to a baseline.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root and in `legacy/`, after every commit but a red one. No step changes anything under `src/Core.*`, `database/` or `docs/contracts/`.

1. **A year of 366 days** (R30). The rule R87 of LG6 and its behaviour check, run once against a legacy bank. It has no red, as LG6's checks have none: the check is shown to assert.
2. **`extend`** (R10 to R12), in `legacy/`. Red, then green.
3. **`figures`** (R15), in `Migration.Extract`. Red, then green.
4. **The reader of plans, and the dates of a run** (R9, R16 as far as a refusal of the plans goes). Red, then green.
5. **The business of a run, and an account that leaves it** (R17, R18). Red, then green.
6. **`forward`: booking a date** (R16, R19). Red, then green.
7. **`forward`: closing a date, the core's own comparisons, and a second start** (R20 to R22). Red, then green.
8. **The allowed difference rules, and how each figure is held** (R24 to R26). Red, then green.
9. **`compare` and the parallel run report** (R23, R28). Red, then green.
10. **The script** (R1 to R8, R13, R14). Red, then green, with the helper of MG7's tests.
11. **Wiring: how to work** (R29, R32 to R34). The two runs by hand, the report and the times, step 10 of the guide, and the other documents.

On 2027-01-02, after the review of MG:

12. **What earlier postings add to the margin of `AD6`** (R26). LG6 R88 was found by the review, and not by a run that failed: both runs of R32 pass with the narrower margin too. Red, then green.
13. **The tax of `AD4`, held to the new core's own rate** (R26). Red, then green.
14. **`AD8` for an account that is due, and for no other** (R26). Red, then green.
15. **The interest and the tax of `AD3`, held to the balance and the rate** (R26). Red, then green. The figures of R32 stay as they are: in the migration bank the new core had to pay the six accounts 709.53, 398.50, 1,039.29, 307.37, 525.38 and 232.31.

After step 15 the new core's side of both runs of R32 was made again, on 2027-01-02: a mock run with `from=reset` and a parallel run with `from=forward`, on copies of the packages, the plans and the legacy figures of 2027-01-01. Both exit with `0`, and each report is the one of that day, byte for byte.

Packages used: none.

MG8 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md) | Section 7, rows 27 and 28: what this spec proposes. Section 8, and the tracking table. Section 9: the documents that this spec names and the roadmap did not. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0009-accrual-interest-payment-and-withholding-tax.md](../adr/0009-accrual-interest-payment-and-withholding-tax.md), [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), [../adr/0010-what-a-migration-brings-into-the-new-core.md](../adr/0010-what-a-migration-brings-into-the-new-core.md), [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments, and [../adr/README.md](../adr/README.md) | ADR 0009 point 42 and Consequences: each of the six differences as this spec decides it, and that a year of 366 days is LG6 R87. ADR 0004, "What is left open": the rounding of interest and of tax as `AD6` and `AD7`. ADR 0010 points 31 and 41: that the rounded opening figure is half a minor unit of `AD6`, and that a step which writes history anew takes its account out of a parallel run. ADR 0001 points 47 and 48: a second script at the root. |
| When this spec is accepted | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md), [../README.md](../README.md) | Section 7, rows 12, 22, 27, 28 and 29, as decided. Principle 8: that two rules leave an account out and have no bound. The tracking table. "Current work". |
| Step 1 | [lg6-verifying-fineracts-behaviour.md](lg6-verifying-fineracts-behaviour.md), [lg2-reference-data.md](lg2-reference-data.md), [lg4-advancing-the-business-date.md](lg4-advancing-the-business-date.md), [mg6-the-bank-that-is-migrated-and-its-dirty-data.md](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) | LG6 R87, and R65 with what MG8 decided for each difference. "What these rules do not see" of each: a year of 366 days, as seen. |
| Step 2 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md), [lg4-advancing-the-business-date.md](lg4-advancing-the-business-date.md), [mg6-the-bank-that-is-migrated-and-its-dirty-data.md](mg6-the-bank-that-is-migrated-and-its-dirty-data.md), [lg3-the-generator.md](lg3-the-generator.md), `legacy/README.md` | LG1 R19 and R33: the verb `extend`. LG4 R18 and R20: a bank that is carried on. MG6 R3 and R29, and "MG6 leaves these to later items": the words that `extend` takes, and that it puts the impossible states right. LG3 R20: that a parallel run reads the text of a plan. |
| Steps 3 to 9 | [mg4-the-extract.md](mg4-the-extract.md), [mg2-data-profiling-and-the-mapping-spec.md](mg2-data-profiling-and-the-mapping-spec.md), [mg9-transform-and-package.md](mg9-transform-and-package.md), [mg5-load-and-the-migration-reconciliation.md](mg5-load-and-the-migration-reconciliation.md) | MG4 R1, R4 and R5: the verbs `figures`, `forward` and `compare`, and that `Migration` reads a plan by a reader of its own. MG2 R2: the third user of the one reader of an extract. "Leaves these to later items" of each: the parallel run, as built. MG5 R3: the setting of the settlement accounts. |
| Step 10 | [mg7-the-mock-run-by-one-command.md](mg7-the-mock-run-by-one-command.md) | "MG7 leaves these to later items", and R21: step 10, as built. |
| Step 11 | [../guides/mg-closing-demo.md](../guides/mg-closing-demo.md), [../guides/migration-tool.md](../guides/migration-tool.md), [../guides/build-and-test.md](../guides/build-and-test.md) | What R33 and R34 list. |
| When MG8 lands | [../glossary.md](../glossary.md), [../overview.md](../overview.md), [../roadmaps/README.md](../roadmaps/README.md) | "Parallel run", as built, and the terms "Allowed difference rule", "Legacy figures" and "Parallel run report". Section 4.6 of the overview: the parallel run, as one command. The item MG8 in the map. |
| When MG8 lands | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md), [../README.md](../README.md) | Section 7, rows 27 and 28, with what was built, what the two runs gave and how long they took. The tracking table, and "Current work". |
