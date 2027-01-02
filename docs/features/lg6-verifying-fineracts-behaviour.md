---
title: "LG6: Verifying Fineract's behaviour"
status: accepted
language: en
created: 2026-12-20
updated: 2027-01-02
related:
  - docs/README.md
  - docs/roadmaps/ch-channel-layer.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/README.md
  - docs/roadmaps/lg-legacy-bank.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/features/lg1-fineract-running-locally.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg3-the-generator.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/lg5-control-reports.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/features/mg4-the-extract.md
---

# LG6: Verifying Fineract's behaviour

The sixth and last item of the [LG roadmap](../roadmaps/lg-legacy-bank.md). It stands on [LG1](lg1-fineract-running-locally.md), for the client and the live checks; on [LG2](lg2-reference-data.md), for the products and cash accounting; on [LG3](lg3-the-generator.md), for how a customer, an account and a transaction are made; on [LG4](lg4-advancing-the-business-date.md), for the business date, the jobs and `postInterest`; and on [LG5](lg5-control-reports.md), for Fineract's report `Trial Balance Table`. It verifies what [ADR 0003](../adr/0003-clock-and-business-date.md), [ADR 0004](../adr/0004-money-currency-and-rounding.md) and [ADR 0005](../adr/0005-the-channel-layer-owns-its-store.md) say of Fineract under "What is left open".

## Summary

LG6 writes down what Fineract does, one rule for each observation, and gives each rule a check that makes Fineract do it again. CH and MG are built on these rules. A later spec cites a rule (`LG6 R33`) and does not repeat it (LG roadmap, section 7, row 2).

It adds:

- the rules R9 to R45, each in the words "Fineract does …", for Fineract 1.16.1 as the legacy bank sets it up;
- **behaviour checks**: live checks that write. Each makes Fineract do one thing, on a customer and an account it opens for itself, and compares what Fineract then holds with a rule;
- a second environment variable, without which no behaviour check runs, so that a run of the other live checks never writes;
- the rules R46 to R53: what was seen by hand and no check can make again, each with the reason;
- the rules R54 to R65, for whoever writes to Fineract or reads from it: the legacy tooling, the Fineract adapter and MG6;
- a section of `legacy/README.md`;
- the rules R67 and R68, added on 2026-12-22 for the Fineract adapter ([CH9](ch9-the-fineract-adapter-reading.md) R43): what the journal shows of one account, and what a journal entry says of its transaction. Each has a behaviour check;
- the rule R69, added on 2026-12-22 for the bookings of the payments module ([CH4](ch4-payment-instructions.md) R42): a transaction read by its id shows its external id. It has a behaviour check;
- the rules R70 to R72, added on 2026-12-23 for what a backend refuses ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R8): an account that Fineract does not have, a closed account, and a blocked one. Each has a behaviour check;
- the rules R73 to R83, added on 2026-12-30 for the bank that is migrated ([MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) R38): client identifiers, a rate that changes, accounts dated long before, what goes on on a blocked account and under a hold, interest on a closed account, an account that was never approved, the journal by date, and a balance written into Fineract's database. R73 to R81 each have a behaviour check, and R82 and R83 were seen by hand;
- the rules R84 to R86, added on 2026-12-30 for the extract ([MG4](mg4-the-extract.md) R15): `calculateInterest` where there is nothing to bring up, a figure of interest when the business date moves, and the running balance that a read of a GL account gives. R84 has a behaviour check, and R85 and R86 were seen by hand;
- the rule R87, added on 2027-01-01 for the parallel run ([MG8](mg8-the-parallel-run.md) R30): a year of 366 days;
- the rule R88, added on 2027-01-02 for the same ([MG8](mg8-the-parallel-run.md) R25, `AD6`): interest on interest that was not rounded.

It adds no production code and no verb: a behaviour check is a test.

It answers what the roadmap asked (LG roadmap, item LG6):

| Question | Answer | Rule |
|---|---|---|
| Why was interest at an exact half rounded up? | It is not. Interest is rounded half to even, as the setting `rounding-mode` says. In 21 tries at two rates every exact half went to the even digit. Eight of them went up, which is what "rounded up" looks like when only such cases are tried. | R15 |
| How is withholding tax rounded? | Half to even, to the product's decimal places. A tax that rounds to zero is not booked at all. | R16 |
| Do the transactions of one account always become visible in the order of their ids? | None was seen out of order, in one account or across accounts. That is not proof. And the order of ids is not the order of dates, nor the order in which Fineract works out the running balances. | R20, R52 |
| Can a transfer between accounts carry an external id? | No. Fineract takes the field without an error and keeps it nowhere. A transfer is refused in the legacy bank as it stands. | R45, R50 |
| What does a repeat of a request do while the first try is still running? | It is answered with the first try's answer, and nothing is booked twice. | R31 |
| What does "in multiples of" do to interest? | Nothing that was seen: not to a deposit, to interest or to tax. | R17 |
| What does `calculateInterest` do? | It brings the interest an account has earned and not yet been posted up to the business date, and adds no transaction. | R21, R48 |
| What does the job "Post Interest For Savings" do under cash accounting? | It posts nothing and ends as a success. | R22 |
| What does `reverse` leave? | With an interest posting after the transaction, a failure with the status `500` and nothing changed. Otherwise a transaction that one list of the account's history shows and the other does not. The wrong balance of the informal check was not seen again. | R39, R53 |
| What does an undone transaction do to the GL, and which journal entry carries the last balance of a GL account after a back-dated one? | An undoing adds journal entries and marks none. After a back-dated entry the entry with the highest id no longer carries the last balance. | R34, R43 |

It found what nobody had asked:

| Finding | Rule |
|---|---|
| Interest is worked out on a balance from which the tax withheld was never taken off. | R18 |
| An undone transaction keeps its external id: the id can never be used again. | R26 |
| An `Idempotency-Key` is kept with the kind of request, not with the account: the same key on a deposit to another account is answered with the first deposit's answer. | R29 |
| Undoing an interest posting leaves its tax, and the next `postInterest` withholds the tax a second time. | R37 |
| Undoing a hold marks the hold as reversed and leaves the money on hold. | R38 |
| The running balance beside a transaction has every hold in place taken off, also beside later transactions. | R40 |

It makes the choices the roadmap left to it (LG roadmap, section 7), and some the roadmap did not expect:

| Row | Choice | Rule |
|---|---|---|
| 15 | A check writes only to customers and accounts it opens for itself, whose external ids begin with `CHK-`. Two kinds of exception are named: two products for checks, and two jobs that a check starts. | R4, R5 |
| 15 | A behaviour check runs only when a second variable, `MYBANK_LEGACY_TEST_FINERACT_WRITES`, says so. | R2 |
| Principle 5 | No check moves the business date. A check that needs an interest posting opens its account dated in the past, which Fineract allows, and asks for the interest. | R6 |
| Principle 8 | Eight observations have no check: a check would have to move the business date, change the reference data or win a race. They are marked as seen by hand, with the reason. The principle is reworded to allow that. | R46 to R53 |
| Closing demo | The checks are the last step of the closing demo: after them the bank is not the baseline, and a control report is refused. | R7 |
| 14 | No behaviour is explained from Fineract's source: it was not read. Each thing that looks like a defect has a rule that says what was seen and a rule that keeps the bank safe from it. | R54 to R65 |

LG6 leaves these to later items:

- canned responses of the Fineract adapter, and the adapter itself: CH9. Nothing under `tests/` refers to `legacy/` (LG roadmap, section 6);
- how the Fineract adapter finds an undoing, makes its position safe and gets one picture of activity and balance: CH9, with R34, R51, R52, R67 and R68 as what it has to work with;
- how a booking reference is carried into Fineract, by external id, by key or by both: CH4, with R24 to R32;
- a transfer between accounts in the legacy bank, which needs a change to the reference data: the item that first needs one (R45);
- undone and back-dated transactions, and every other kind of dirty data: [MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md), with R33 to R39 and R73 to R83. They are in the migration bank, and the baseline of the default bank stays clean;
- a comparison of Fineract's interest and tax with the new core's, and the list of allowed differences: [MG8](mg8-the-parallel-run.md) R24 to R26, with R15, R16 and R18;
- each account's interest as at one date, for an extract: [MG4](mg4-the-extract.md), with R21 and R48. It added R84 to R86. An advance that is asked to works out every active account's interest before the business date moves (LG4 R7);
- a control report of a bank that holds back-dated entries: MG6, which builds one and changes LG5 R15, with R43 and R81.

## Rules

The words of LG1 to LG5 hold here: the tooling, an answer, a refusal, a failure, an error code, `<CUR>`, a job, an advance, closed, the open date, quiet, a kind. Words added below.

- A **behaviour check**, or here a **check**, is a live check that writes (R1). The live checks of LG1 to LG5 only read, and are called **live checks** here.
- A **check customer** and a **check account** are a customer and an account that a check opened for itself (R4).
- To **undo** a transaction is to send Fineract's command `undo` for it. To **reverse** one is to send Fineract's command `reverse`. Neither is the glossary's reversal, which is a posting of the new core.
- A transaction is **back-dated** when its `date` is earlier than the business date Fineract has when it is booked.
- An **entry** of an error is one object of the `errors` of a refusal's body, and its error code is that object's `userMessageGlobalisationCode` (LG1 R17). "Refused with the status `400` and the entry X" means: the error code at the top is `validation.msg.validation.errors.exist`, and one entry has the error code X.
- An **exact half** is an amount whose first decimal place beyond the product's is a 5 with nothing after it: 0.125 for a product with two decimal places.
- **Seen by hand** means: seen while this spec was written, by requests that no check repeats.

Amounts are in NZD unless a rule says otherwise. The daily rate of `SNZD` is 0.01% (LG2 R7), so interest for a balance `B` held `n` days is `B × n × 0.0001`.

### The behaviour checks

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **A behaviour check** is a live check (LG1 R4) that writes. It makes Fineract do one thing, reads what Fineract then holds, and asserts what one rule of R9 to R45, R67 to R81, R84, R87 or R88 says. It is a test in `Tooling.Tests`, beside the live checks. It uses the real client for every request the client can send. A request that carries the header `Idempotency-Key`, or whose response header or exact text the check reads, the check sends itself, with the same address, tenant and credential, as the live checks of LG1 do for the health route. The client does not change. | LG roadmap, principle 8 | Review |
| R2 | **Two variables.** A behaviour check runs only when `MYBANK_LEGACY_TEST_FINERACT` holds the address Fineract listens at (LG1 R4) and `MYBANK_LEGACY_TEST_FINERACT_WRITES` holds `yes`. Without the first it is skipped as a live check is. With the first and without the second it is skipped with a reason that names the second variable and says that the check writes to Fineract. It is skipped as well when `MYBANK_LEGACY_TEST_BANK` says that Fineract holds the migration bank (MG6 R40). So the commands that run the live checks of LG1 to LG5 run no behaviour check, and leave a baseline as it is. No behaviour check runs in CI (LG1 R5). | LG roadmap, principle 7 and section 7 row 5 | Behaviour checks |
| R3 | **Which Fineract.** The checks are run against a baseline: one that `rebuild` built, or that `restore` put back from a backup of one. Every date a check sends is a fixed date from 2026-10-01 to 2026-12-03, the business date Fineract has, or the day after it. So each check first reads the business date, and when it is not from 2026-12-04 to 2026-12-31 the check fails, before it writes anything, and says which dates it needs. The baseline's is 2026-12-06 (LG4 R17). | LG4 R17 and R20 | Behaviour checks |
| R4 | **What a check may write.** A check creates customers with the external id `CHK-C-<h>`, accounts with `CHK-A-<h>`, and transactions with `CHK-T-<h>`, and sends keys `CHK-K-<h>` and client identifiers with keys that begin with `CHK-I-<h>`, where `<h>` is eight hexadecimal digits drawn for the purpose, with a suffix where a check needs several. Every other request of a check that writes names a check account or a transaction of one. A check sends no request that writes to a customer or an account of the generator, no `POST /businessdate`, no `PUT` and no `DELETE`, and it changes no setting, currency, GL account, tax, password or product of the legacy bank. The exceptions are R5, R22, R43 and two of R73 and R74: the check of R73 creates the code value `IRD number` when `load` has not (MG6 R6), and the check of R74 sends a `PUT` for the rate of the check product `KRNZ`, and one for a check account, which Fineract refuses. The ids are drawn at random: principle 3 speaks of the bank the tooling builds, and a bank the checks have written to is not that bank (R7). | LG roadmap, section 7 row 15, and principle 2 | Review; behaviour checks |
| R5 | **The check products.** Some rules need a setting that no product of the legacy bank has. For two of them there are two products, each made as `SNZD` is (LG2 R7 to R9, with the body LG2 gives) but for its name, its short name and one field: `K5NZ`, "Check product, 5% (NZD)", with the rate `5`; and `KMNZ`, "Check product, multiples of 5 (NZD)", with `inMultiplesOf` set to `5`. The check of R74 needs a product whose rate it may change: `KRNZ`, "Check product, rate changed (NZD)", which is `SNZD` but for its name and its short name. A check that needs one of the three looks for it by its short name and creates it when it is missing. No check changes `K5NZ` or `KMNZ`. The check of R74 changes the rate of `KRNZ` at each run, between `3.65` and `4.38`, and no other check uses it. The generator opens no account on them, and `load` does not look for a fifth product (LG2). | R15, R17; LG2 R7 | Behaviour checks |
| R6 | **No check moves the business date.** Only an advance does, by one day (LG4 R12). A check that needs an interest posting opens its customer and its account dated in October or November 2026, books its transactions with dates in the past, and sends `postInterest`: Fineract takes all of these (R11, R12) and posts the interest of every month that has ended (R19). | LG roadmap, principle 5; ADR 0003 point 18 | Review |
| R7 | **After the checks the bank is not the baseline** (LG roadmap, principle 2). It holds customers and accounts of the checks, perhaps two more products, and holds, deposits and journal entries dated the open date. So it is not quiet: `report` refuses it (LG5 R4) until the next advance, and gives another report than the baseline's after it. The live checks of LG5 do not pass on it. The way back is `restore` from a backup of the baseline, or `rebuild`. A second run of the checks on the same Fineract passes: its ids are new, and it finds the check products. In the closing demo of the roadmap the checks are the last step. | LG roadmap, principle 2 and closing demo | By hand |
| R8 | **A check that fails** says that a rule is wrong or that Fineract has changed. The rule is corrected in the same change, and every spec that cites it is read again (LG roadmap, section 7, row 2). When the pinned images change (LG1 R6): `rebuild`, the live checks, then the behaviour checks, before anything else is built on the new Fineract. | LG roadmap, principle 8 and section 6 | Review |

### Errors and concurrent writes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **The status does not say what happened.** Fineract answers `403` to a withdrawal the balance does not cover (the error code `validation.msg.domain.rule.violation`, with the entry `error.msg.savingsaccount.transaction.insufficient.account.balance`) and `403` to a request that breaks a constraint of its database (`error.msg.data.integrity.issue`, R24). It answers `400` to a request its validation refuses, with `validation.msg.validation.errors.exist` at the top and one entry for each fault, and `404` with `error.msg.resource.not.found` to a request for a thing it does not hold. A failure of Fineract's own can have no error code at all: the status `500` with a body of `timestamp`, `status`, `error` and `path` (R39). So a refusal is told from a failure, and one refusal from another, by the error code, as LG1 R16 reads them. | ADR 0005, "What is left open"; LG1 R16 | Behaviour checks; live checks of LG1 |
| R10 | **Concurrent writes to one account.** Of several requests that write to one account at the same time Fineract answers some and refuses the others, with the status `409`, the error code `error.msg.platform.service.query.conflict` and no entry. A request refused so has booked nothing. Each request that was answered has booked one transaction, and the account's balance is the sum of those. Of 24 deposits sent at once, 7 were answered and 17 refused so. | [../roadmaps/README.md](../roadmaps/README.md), section 4; LG3, "Routes and wire shapes" | Behaviour checks |

### Dates

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R11 | **The dates of a transaction.** A transaction's `date` is the date it was sent with. Its `submittedOnDate` is the business date Fineract had when it was booked, whatever date was sent. A date later than the business date is refused, with the status `400` and the entry `error.msg.savingsaccount.transaction.in.the.future`. A date earlier than the account's activation date is refused, with the status `400` and the entry `error.msg.savingsaccount.transaction.before.activation.date`. Every date between the two is taken: Fineract has no closing, and a transaction dated on a closed date (LG4 R15) is booked like any other, as a back-dated one. | ADR 0003, "What is left open" | Behaviour checks |
| R12 | **A customer and an account dated in the past.** Fineract creates a customer whose activation date and `submittedOnDate` are earlier than the business date, and an account whose three dates are (LG3 R26). A customer dated later than the business date is refused, with the status `400` and the entries `error.msg.clients.submittedOnDate.in.the.future` and `error.msg.clients.activationDate.in.the.future`. An account submitted on a later date is refused, with the status `400` and the entry `validation.msg.savingsaccount.summital.cannot.be.a.future.date`, in Fineract's spelling. | LG3, as seen; R6 | Behaviour checks |

### Amounts and rounding

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R13 | **Six decimal places.** Fineract gives an amount of a savings account or of a savings transaction as a JSON number whose text has six decimal places, whatever the product has: `"amount":10.020000`, `"runningBalance":20.020000`, `"accountBalance":37.180000`, `"interestNotPosted":0.020000`. This holds in the search of an account's transactions, in one transaction read by its id, and in the account. | ADR 0004, "What is left open" | Behaviour checks |
| R14 | **An amount with too many decimal places** is rounded to the product's decimal places, half to even, without an error: a deposit of 10.005 is booked as 10.00, 10.015 as 10.02, 10.025 as 10.02, and 7.1249999 as 7.12. One that rounds to zero is booked as a transaction of zero: 0.004 and 0.005 each gave one. An amount sent as zero or below zero is refused, with the status `400` and the entry `validation.msg.savingsaccount.transaction.transactionAmount.not.greater.than.zero`. An amount sent as JSON text, `"12.34"`, is taken as the number. | ADR 0004, "What is left open" | Behaviour checks |
| R15 | **Interest is rounded once, half to even.** The interest of a month is the sum, over its days, of the day's balance times the daily rate (LG2 R7), not rounded on the way, and rounded once when it is posted, to the product's decimal places, an exact half going to the even digit. The table below gives the 21 exact halves that were tried: every one went to the even digit, 8 of them up and 13 down. This is what the setting `rounding-mode`, with the value `6`, says (LG2 R10). The informal check before the roadmap reported halves "rounded up, not to even". That was not seen again. On `K5NZ` the daily rate, 5% over 365, is not an exact decimal, and its halves went to even all the same. | ADR 0004, "What is left open"; LG roadmap, item LG6 | Behaviour checks |
| R16 | **Withholding tax** is 17.5% of the interest of one posting (LG2 R6), rounded to the product's decimal places, half to even. Interest of 31.00 gave tax of 5.42 (5.425) and 35.80 gave 6.26 (6.265): each exact half went down to the even digit. So did 19.00, which gave 3.32 (3.325), and 11.00, which gave 1.92 (1.925), in the try of R49, which was made by hand and has no check. LG2 saw the halves that go up: 0.20 gave 0.04 (0.035), and 1.00 gave 0.18 (0.175). Away from a half: 0.12 gave 0.02, 0.08 gave 0.01, 0.62 gave 0.11, 2.50 gave 0.44, and 40.00 gave 7.00. A tax that rounds to zero is not booked: interest of 0.02 (tax 0.0035) got no tax transaction, where interest that rounds to zero gets a transaction of zero (R19). ADR 0004 point 23 rounds a half away from zero: for interest of 31.00 the new core would withhold 5.43. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R11 it does: it rounds RWT half away from zero, and Inland Revenue's rule names no rounding mode. A tax that rounds to zero is not booked there either, and leaves a record. | ADR 0004, "What is left open" and Amendments; LG2, as seen | Behaviour checks |
| R17 | **"In multiples of"** changed nothing that was seen. On `KMNZ`, deposits of 10,000.00, 12.34, 7.50 and 2.49 dated 2026-11-01 were booked as sent. The interest of November was 30.07 (10,022.33 for 30 days is 30.06699) and its tax 5.26: what R15 and R16 give without the setting. | ADR 0004, "What is left open"; LG2, "What these rules do not see" | Behaviour checks |
| R18 | **Interest does not see the tax withheld.** Fineract works out interest on a balance from which no withheld tax was taken off. An account that holds 10,000.00 from 2026-10-01 is posted 31.00 for October, and 5.42 of tax is withheld: its balance is 10,025.58. For November it is posted 30.09, which is 10,031.00 for 30 days (30.093), and not 30.08, which 10,025.58 would give (30.07674). Its tax is 5.27 and its balance 10,050.40. The same was seen for December, by hand (R47). The interest earned and not yet posted (R21) is worked out the same way. What of the interest of earlier months is in that balance is R88. A bank that takes the tax off the balance before it works out interest pays less than Fineract does, from the second month on. The new core is such a bank ([PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R16): it takes the tax off the balance in the pay step, before the day's accrual is worked out. | Seen while this spec was written | Behaviour checks |

The exact halves of R15. Each account was opened on the date of its one deposit and held it to the end of November, and `postInterest` was sent on 2026-12-06.

| Product | Balance | Deposited on | Days | Interest, exact | Posted |
|---|---|---|---|---|---|
| `SNZD` | 2.00 | 2026-11-06 | 25 | 0.005 | 0.00 |
| `SNZD` | 10.00 | 2026-11-06 | 25 | 0.025 | 0.02 |
| `SNZD` | 30.00 | 2026-11-06 | 25 | 0.075 | 0.08 |
| `SNZD` | 50.00 | 2026-11-06 | 25 | 0.125 | 0.12 |
| `SNZD` | 250.00 | 2026-11-06 | 25 | 0.625 | 0.62 |
| `SNZD` | 1,002.00 | 2026-11-06 | 25 | 2.505 | 2.50 |
| `K5NZ` | 36.50 | 2026-11-30 | 1 | 0.005 | 0.00 |
| `K5NZ` | 109.50 | 2026-11-30 | 1 | 0.015 | 0.02 |
| `K5NZ` | 182.50 | 2026-11-30 | 1 | 0.025 | 0.02 |
| `K5NZ` | 255.50 | 2026-11-30 | 1 | 0.035 | 0.04 |
| `K5NZ` | 36.50 | 2026-11-28 | 3 | 0.015 | 0.02 |
| `K5NZ` | 109.50 | 2026-11-28 | 3 | 0.045 | 0.04 |
| `K5NZ` | 182.50 | 2026-11-28 | 3 | 0.075 | 0.08 |
| `K5NZ` | 255.50 | 2026-11-28 | 3 | 0.105 | 0.10 |
| `K5NZ` | 328.50 | 2026-11-28 | 3 | 0.135 | 0.14 |
| `K5NZ` | 401.50 | 2026-11-28 | 3 | 0.165 | 0.16 |
| `K5NZ` | 7.30 | 2026-11-06 | 25 | 0.025 | 0.02 |
| `K5NZ` | 21.90 | 2026-11-06 | 25 | 0.075 | 0.08 |
| `K5NZ` | 36.50 | 2026-11-06 | 25 | 0.125 | 0.12 |
| `K5NZ` | 51.10 | 2026-11-06 | 25 | 0.175 | 0.18 |
| `K5NZ` | 65.70 | 2026-11-06 | 25 | 0.225 | 0.22 |

Away from a half, `K5NZ` posted 9.90 for 2,409.00 held 30 days and 0.55 for 401.50 held 10 days: both exact. These two were seen by hand, and no check makes them again.

### Interest

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R19 | **`postInterest`** on an account posts the interest of every month that has ended and has no posting yet. For each month it adds a transaction "Interest posting", dated the first day of the next month, and, on a product that withholds tax, a transaction "Withhold Tax" of the same date (R16). Neither has an external id. Both have the business date as their `submittedOnDate`. Several months that are due are posted by one request. A second `postInterest` changes nothing. On a savings product, interest that rounds to zero, and the interest of an account that held nothing, is posted as a transaction of zero, with no tax and no journal entry. On a corporate product, where the rate is zero, nothing is posted. | LG2, LG4 and LG5, as seen | Behaviour checks; live checks of LG4 |
| R20 | **Ids, dates and running balances have three orders.** The ids of the transactions that one `postInterest` adds follow no rule: the tax was seen with the lower id and with the higher, and the transactions of a later month with lower ids than those of an earlier one. Fineract works out the `runningBalance` beside each transaction in the order of the dates, and on the date of a posting it takes the interest before the tax, whatever their ids. So the transaction with the highest id is not always the one whose running balance is the balance of the account. A transaction that is reversed shows a running balance of zero. | ADR 0005, "What is left open"; LG2, as seen | Behaviour checks |
| R21 | **Interest earned and not yet posted.** `summary.interestNotPosted` is rounded to the product's decimal places and counts the business date itself: an account that held 10.02 from 2026-12-01 showed 0.01 on 2026-12-06 (0.006012). After a deposit, a withdrawal or a `postInterest` on an account, its `summary.lastInterestCalculationDate` is the business date (LG5 R13). The command `calculateInterest` adds no transaction and changes no balance. What it does to an account whose figure is as at an earlier date is R48, and to one that has nothing to bring up R84. | [../roadmaps/README.md](../roadmaps/README.md), section 4; LG5 R13 | Behaviour checks |
| R22 | **The job `SA_PINT`**, "Post Interest For Savings", posts nothing under cash accounting. An account on `SNZD` that held 10,000.00 from 2026-11-01, with the interest of November due, was left without a posting by a run of the job, and the run ended with the `status` `success` and no error message. A `postInterest` on the account then posted 30.00 and withheld 5.25. The job stayed off (LG4 R1): starting a job does not switch it on. One check starts this job, which is a request about every account of the bank. On a baseline no account of the generator has interest due, so a job that did work could post none to them. | LG2, as seen; LG roadmap, item LG6 | Behaviour checks |
| R23 | **Closing an account does not post its interest.** `close` with `withdrawBalance` true, on an account on `SNZD` that held 10,000.00 from 2026-11-01, paid the balance out as a withdrawal dated the closing date and closed the account. It posted no interest, though the interest of November was due, and the closed account went on showing an amount in `interestNotPosted`. `close` on an account with a balance, without `withdrawBalance`, is refused, with the status `400` and the entry `validation.msg.savingsaccount.close.results.in.balance.not.zero`. | LG3, as seen | Behaviour checks |

### External ids and the `Idempotency-Key`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R24 | **The external id of a savings transaction is unique** among the savings transactions of all accounts, a hold and a release included. A second transaction with one in use is refused, on the same account and on another, with the status `403` and the error code `error.msg.data.integrity.issue`, at the top and in its one entry. The text beside it repeats the database's message and names the constraint `uk_m_sat_external_id`. The refused request books nothing, and it does not get the outcome of the first. | ADR 0005, "What is left open"; LG3, as seen | Behaviour checks |
| R25 | **A transaction is read by its external id**, through a route that names its account: `GET /savingsaccounts/external-id/{account}/transactions/external-id/{id}`. An external id that no transaction has is the refusal `error.msg.resource.not.found`, with the status `404` and the entry `error.msg.saving.account.trasaction.external.id.invalid`. The external id of a transaction of another account is the same refusal with the entry `error.msg.saving.account.trasaction.id.invalid`. Both entries are in Fineract's spelling. | ADR 0005, "What is left open" | Behaviour checks |
| R26 | **An undone transaction keeps its external id.** After an undo (R33) the transaction is still read by its external id, with `reversed` true, and a new transaction with that external id is refused as in R24. An external id is used once, for good. | Seen while this spec was written | Behaviour checks |
| R27 | **One series of ids.** Fineract numbers the savings transactions of all accounts in one series: a transaction booked later has a higher id, whatever its account and whatever its date. A request that was refused by R24 uses up an id: after two such refusals the next transaction's id was three higher than the last. | ADR 0005, "What is left open"; LG3, as seen | Behaviour checks |
| R28 | **A repeat with the same `Idempotency-Key`** is answered with the first response, byte for byte, and with the header `x-served-from-cache: true`. It books nothing. Fineract does not compare the two requests: a deposit of another amount on another date under the same key gets the first deposit's answer. A key on a `GET` does nothing. A read with a key is made anew: it has no `x-served-from-cache`, and a second read under the same key shows what Fineract holds then, not what the first showed. And the key is not taken: a deposit under it afterwards is carried out. | ADR 0005, "What is left open" | Behaviour checks |
| R29 | **What a key belongs to.** Fineract keeps a key with the kind of request, and not with the account. The key of a deposit to one account, sent with a deposit to another account, is answered with the first deposit's answer, which names the first account, and nothing is booked on the second. The same key sent with a withdrawal is a new request, and is booked. A key of 50 characters is taken. One of 51 is refused, with the status `403` and the error code `error.msg.data.integrity.issue`, and nothing is booked. | Seen while this spec was written | Behaviour checks |
| R30 | **A key remembers a refusal.** A withdrawal that is refused for lack of money, sent again with the same key after a deposit that covers it, is answered with the same refusal and `x-served-from-cache: true`, and nothing is booked. A refused booking leaves no transaction, so only the key remembers it. | ADR 0005, "What is left open"; LG3 R30 | Behaviour checks |
| R31 | **A repeat while the first try is still running** is answered with the first try's answer. Three deposits with one key, sent at the same moment, booked one transaction: one response was the answer, and the other two were the same answer with `x-served-from-cache: true`. That was so in four tries of four. | LG roadmap, item LG6 | Behaviour checks |
| R32 | **Keys are kept.** The job that forgets keys is `COM_PURG`, "Purge Processed Commands". It is off, as every job is (LG4 R1). The setting it reads, `purge-processed-commands-older-than-days`, has the value 30 and is not enabled. The job was not run. In the legacy bank a key is remembered for as long as the bank lives. | ADR 0005, "What is left open" | Behaviour checks |

### Changing history

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R33 | **An undo marks the transaction in place.** `undo` sets the transaction's `reversed` to true and adds no transaction. The transaction keeps its id, its date, its amount and its external id. It shows a running balance of zero, `isReversal` false and an `originalTransactionId` of zero, and no field says when it was undone. The account's balance and the running balances beside the later transactions are worked out again. The answer names the account, not the transaction. A second undo of the same transaction is answered with the status `200` and changes nothing. | ADR 0005, "What is left open"; [../roadmaps/README.md](../roadmaps/README.md), section 4 | Behaviour checks |
| R34 | **An undo adds to the GL.** For an undone deposit, withdrawal, interest posting or tax, Fineract adds two journal entries with new ids, under the same `transactionId` as the two it made first (`S` and the transaction's id), on the same two GL accounts with the sides exchanged. They are dated the transaction's date, and their `submittedOnDate` is the business date of the undoing. No journal entry is marked `reversed`. So the journal only grows, and it shows an undoing as entries with new ids, which the transactions do not. | LG5, "What these rules do not see" | Behaviour checks |
| R35 | **A change before an interest posting makes the posting anew.** When a transaction dated before an interest posting is undone, or one is booked with such a date, Fineract marks that posting and its tax as reversed, in place and with journal entries as in R34, and adds a new posting and a new tax with new ids, the same date, and the business date as their `submittedOnDate`. The amounts follow the new history. An account that held 10,000.00 from 2026-11-01, was paid 5,000.00 on the 11th and paid out 2,000.00 on the 21st was posted 38.00 and 6.65. After the undo of the 5,000.00 it had 28.00 and 4.90. After a deposit of 3,000.00 dated 2026-11-05 it had 35.80 and 6.26. A transaction dated after the last posting changes no posting. The new core does otherwise: it makes no interest payment anew. The close of the business date on which such a posting was booked records the difference as an interest adjustment, and the next interest payment carries it ([PE6](pe6-interest-after-a-back-dated-posting.md) R9 to R16). So after a back-dated posting an interest posting of Fineract's is another one, and an interest payment of the new core's is what it was. | ADR 0005, "What is left open"; [../roadmaps/README.md](../roadmaps/README.md), section 4 | Behaviour checks |
| R36 | **What Fineract will not rewrite.** An undo that would take the balance below zero at a later transaction is refused, with the status `400` and the entry `validation.msg.savingsaccount.undotransaction.results.in.balance.going.negative`: a deposit of 100.00 under a withdrawal of 80.00. A back-dated withdrawal that a later balance does not cover is refused as any withdrawal is for lack of money (R9). | Seen while this spec was written | Behaviour checks |
| R37 | **Undoing an interest posting leaves its tax.** Fineract takes an undo of an interest posting. The posting is marked reversed, and its tax is not: the account has tax withheld and no interest posted. A `postInterest` then posts the interest again and withholds the tax a second time: 10.50 of tax for 30.00 of interest. An undo of the first tax puts the account right. | Seen while this spec was written | Behaviour checks |
| R38 | **Undoing a hold leaves the money on hold.** Fineract takes an undo of a hold and marks the hold as reversed. The account's amount on hold and its available balance stay as they were. The hold can still be released, and the release is then listed as reversed. | Seen while this spec was written | Behaviour checks |
| R39 | **`reverse`.** When no interest posting is dated after the transaction, `reverse` marks it as reversed, as an undo does (R33, R34), and adds a transaction: the same kind, amount and date, `isReversal` true, `originalTransactionId` the id of the original, no external id, and `reversed` false. The answer names the added transaction. The added transaction is read by its id and is listed with the account (`associations=transactions`), and the search of the account's transactions does not list it. It has no journal entry. When an interest posting is dated after the transaction, `reverse` is a failure: the status `500`, a body with no error code, and nothing changed. The informal check before the roadmap saw a wrong balance after the next interest posting. That was not seen again (R53). | [../roadmaps/README.md](../roadmaps/README.md), section 4; LG roadmap, item LG6 | Behaviour checks |

### Holds

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R40 | **A hold changes the running balance and not the balance.** A hold is listed among the account's transactions as `onHold`, a debit. The account's `accountBalance` stays, and its `availableBalance` falls by the amount, which `savingsAmountOnHold` shows. The running balance beside the hold has the amount taken off, and so has the running balance beside every later transaction while the hold is in place: on an account of 21.00 with a hold of 5.00, a deposit of 10.00 showed 26.00, and the balance was 31.00. A release is listed as `release`, a credit, with the running balance put back, and the hold then names it in `releaseTransactionId`. Neither has a journal entry. A hold dated before the account's latest transaction is refused, with the status `400` and the entry `validation.msg.savingsaccount.date.validation.msg.date.can.not.be.before.last.transaction.date`. A second release is refused, with the status `400` and the entry `validation.msg.savingsaccount.amount.validation.msg.amount.is.not.on.hold`. A withdrawal that the available balance does not cover is refused for lack of money (R9). | [../roadmaps/README.md](../roadmaps/README.md), section 4; LG3, as seen | Behaviour checks |

### The GL

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R41 | **What a transaction books under cash accounting.** A deposit: debit Settlement, credit Customer deposits. A withdrawal: debit Customer deposits, credit Settlement. An interest posting: debit Interest expense, credit Customer deposits. Tax: debit Customer deposits, credit Withholding tax payable. Each is two journal entries, dated the transaction's date, in the currency of the product, with the `transactionId` `S` and the transaction's id. A hold, a release and an interest posting of zero have none. | LG2, LG3 and LG5, as seen | Behaviour checks |
| R42 | **The journal explains the account.** For one account, over the journal entries of all its transactions, the reversed ones included, the credits less the debits on Customer deposits equal the account's balance. This holds after undos, after back-dated transactions and after postings made anew (R34, R35). | LG5 R16 | Behaviour checks |
| R43 | **Running balances after a back-dated entry.** The journal entries of a transaction have no running balance (`runningBalanceComputed` false) until the job `ACC_RBAL` has run (LG4 R2). The job gives each entry the balance of its GL account in the order of the entries' dates. So after a back-dated transaction the entry with the highest id is a back-dated one, and it carries the balance as at its date, not the last balance of the GL account: for `1010-NZD` it carried 961,001.07 where Fineract's report `Trial Balance Table` gave 2,574,911.58. The entry that is latest by date, and by id within that date, carried the figure of Fineract's report. One check starts this job, as an advance does. LG5 R15 reads the entry with the highest id. That is right for a bank with nothing back-dated, which the baseline is. R81 makes it a rule for every GL account, by a read that asks for the latest date first. | LG5, "What these rules do not see" | Behaviour checks |

### Customers, accounts and transfers

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R44 | **What Fineract refuses of a customer and an account.** A second customer with an external id in use: the status `403` and `error.msg.client.duplicate.externalId`. A second account with one in use: `403` and `error.msg.savingsaccount.unknown.data.integrity.issue`. To approve an account twice: `400` and the entry `validation.msg.savingsaccount.approval.not.in.submittedandpendingapproval.state`. A deposit without a `paymentTypeId`: `400` and the entry `validation.msg.savingsaccount.transaction.paymentTypeId.cannot.be.blank`. | LG2 and LG3, as seen | Behaviour checks |
| R45 | **A transfer between accounts is refused** in the legacy bank as LG2 loads it: the status `404`, the error code `error.msg.resource.not.found` and the entry `error.msg.financialActivityAccount.not.found`. Fineract wants one GL account named for all such transfers (LG2). What a transfer does once one is named is R50. | LG2, as seen | Behaviour checks |

### What the live checks of LG1 to LG5 hold

These observations are kept by a live check that exists. LG6 adds no check for them.

| Observation | Held by |
|---|---|
| A path that does not exist is a failure with the status `404`, and a thing that does not exist is a refusal with the same status. | The live checks of LG1 (LG1 R16) |
| The business date is switched on. Fineract has a business date and a close-of-business date, the second the day before the first. | The live checks of LG2 and LG4 (LG2 R26, LG4 R23) |
| The reference data is as LG2 rules it, and each product has two decimal places and cash accounting. | The live checks of LG2 |
| A customer and an account are found by their external ids, and one that is not there is a refusal with the status `404`. | The live checks of LG2 and LG3 |
| No job is on. The latest run of `ACC_RBAL` was a success, and the latest journal entry has its running balance. | The live checks of LG4 |
| The interest and the tax of the first ordinary account, 5.29 and 0.93, and no interest on a corporate account. | The live checks of LG4 |
| Fineract's report `Trial Balance Table`, the running balances of the journal entries and the accounts' balances agree, and no account's interest is as at a date after the close-of-business date. | The live checks of LG5 (LG5 R24) |

### Seen by hand

No check makes these again (LG roadmap, principle 8). Each was seen on 2026-12-20, on the Fineract this spec was written on. A later spec may cite one as it cites any rule, and says then that it was seen by hand.

| Id | Rule | Why no check |
|---|---|---|
| R46 | **Fineract moves its business date wherever it is told.** `POST /businessdate` moved the business date from 2026-12-06 back to 2026-11-01, on to 2026-12-01, on to 2027-01-01 and back to 2026-12-06. Each was answered with the status `200` and both dates under `changes`, the close-of-business date the day before. With the date at 2026-11-01, a deposit dated 2026-11-02 was refused as in the future (R11), though Fineract held transactions dated up to 2026-12-06, and a posting made then had 2026-11-01 as its `submittedOnDate`. | A check does not move the business date (R6). |
| R47 | **Interest month by month is interest all at once.** One account that held 10,000.00 from 2026-10-01 was posted its interest on 2026-11-01, on 2026-12-01 and on 2027-01-01, with the business date moved to each. Another was posted all three months by one `postInterest` on 2027-01-01. Both had 31.00, 30.09 and 31.19 of interest, 5.42, 5.27 and 5.46 of tax, and a balance of 10,076.13. December's 31.19 is 10,061.09 for 31 days (31.189): the balance without the tax taken off (R18). | It needs the business date moved. R18 shows the two months that can be had without. |
| R48 | **`calculateInterest` brings a figure up to date.** Account `99-0001-0000045-000` of the baseline showed `interestNotPosted` 0.80 as at 2026-12-01. After `calculateInterest` it showed 4.78 as at 2026-12-06, the business date: 7,970.95 for six days is 4.78257. It had no new transaction. An advance that is asked for every account's interest is built on this (MG4 R12). | Only an account that was last written to on an earlier business date has a figure to bring up, and a check's account is always written to on the business date. It was seen on an account of the generator, which a check does not write to (R4). |
| R49 | **`postInterestAsOn`.** The transaction command `postInterestAsOn`, with the date 2026-11-20 and `isPostInterestAsOn` true, on an account that held 10,000.00 from 2026-11-01, posted 19.00 dated 2026-11-20 with 3.32 of tax, and with them the rest of November, 11.00 dated 2026-12-01 with 1.92 of tax. The interest is the month's 30.00. The tax is 5.24, where one posting gives 5.25. A `postInterest` afterwards changed nothing. | Nothing in LG, CH or MG's plan sends it. MG6 starts here if it wants an account that was closed with its interest posted (LG3). |
| R50 | **A transfer, once a GL account is named for it.** With the financial activity "liability transfer" mapped to `2900-NZD`, `POST /accounttransfers` between two accounts on `CNZD` booked a withdrawal on the one and a deposit on the other, dated the transfer date, each with two journal entries through `2900-NZD`. An `externalId` in the request was taken without an error and kept nowhere: not in the transfer and not in either transaction. A repeat with the same `Idempotency-Key` was answered from the cache (R28). | It needs a change to the reference data, which a check does not make (R4), and which the legacy bank does not have (R45). |
| R51 | **One response is not one picture.** While 24 deposits were sent to one account at once, one of 24 reads of the account with its transactions showed a balance of 0.00 beside one deposit of 1.00. | It is a race. A check cannot make it happen, and a check that passes when it does not happen shows nothing. The check of R10 writes to its output how many of its reads disagreed. |
| R52 | **No transaction was seen out of the order of its id.** In those 24 reads of one account, no transaction became visible after one with a higher id. With 8 accounts written to at once, 6 deposits each, 28 reads of the latest journal entries saw 96 new entries, and none became visible after one with a higher id. This is not proof that none can. Within one account, concurrent writes are refused (R10), so its transactions are booked one after another. | It is a race, and a passing check would be no proof either. |
| R53 | **Interest after a `reverse`.** On an account with a posting of 2026-12-01, a deposit of 700.00 dated 2026-12-03 was reversed (R39). With the business date moved to 2027-01-01, `postInterest` posted 46.62 for December: 15,040.00 for 31 days (46.624), the balance without the tax taken off (R18). Neither the deposit nor the added transaction counted. A reverse before any posting, followed by a `postInterest` for two months, also gave what an account without the deposit gets. | It needs the business date moved. And the tooling does not reverse (R54), so nothing is built on what a reverse leaves. |

What earlier specs saw and LG6 does not make again:

| Observation | Seen in | Why not again |
|---|---|---|
| The scheduler starts again when Fineract starts, and a job that is off stays off. | LG4 | It needs a restart of Fineract's container, which a test does not do. The live checks of LG4 hold what follows from it: no job is on. |
| Under accrual accounting each day's rounding stays in the GL. | LG2 | The legacy bank uses cash accounting (LG2 R9), and no later item builds on accrual accounting in Fineract. |
| What Fineract does not enforce of a product, a GL account and a tax group; the start date it gives a tax component. | LG2 | A check would leave pieces of reference data behind that cannot be told from the bank's. `load` checks every piece it relies on. |
| Two persons of the same names are both created; a customer and an account are made by the requests LG3 gives. | LG3 | Every check makes its customer and its account so, and the live checks of LG3 hold the rest. |

### For whoever writes to Fineract, or reads from it

These hold for the legacy tooling, for the Fineract adapter (CH2, CH4) and for MG6, each within its own spec. A spec that goes against one says why.

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R54 | **Undo, never reverse.** A transaction is taken back by `undo`. `reverse` is never sent: it fails when an interest posting lies after the transaction, and otherwise leaves a transaction that two lists of one account show differently (R39). | R39 | Review |
| R55 | **Three things are never undone**: an interest posting, a tax, and a hold. An interest posting is put right by changing what it was worked out from, and Fineract then makes it anew (R35). A hold is released (R37, R38). | R37, R38 | Review |
| R56 | **An external id is used once.** Every booking carries an external id that no other booking has ever had, an undone one included (R24, R26). Before a booking is sent again after no response, it is looked for by its external id (R25). | R24 to R26 | Review |
| R57 | **A key, if one is used,** is new for every booking, whatever its account and its kind, has at most 50 characters, and is not sent with a request that may be refused for a reason that can pass: the refusal would be remembered (R28 to R30, R32). | R28 to R32 | Review |
| R58 | **No amount is sent that Fineract would round.** An amount has at most the decimal places of its product, and is above zero (R14). Fineract rounds without a word, and books zero. | R14 | Review |
| R59 | **One write to an account at a time.** A conflict (R10) has booked nothing, and the request may be sent again. A request that got no response may have been booked: R56. | R10 | Review |
| R60 | **Interest is posted by `postInterest`**, one account at a time, and never by the job `SA_PINT` (R22). An account that has earned interest is posted its interest before it is closed, or is not closed (R23). MG6 goes against this on purpose (MG6 R9 and R13): an account that was closed with interest that was never posted is one of its kinds of dirty data. | R19, R22, R23 | Review |
| R61 | **A running balance is not a balance.** `runningBalance` has the holds taken off and follows the order of dates. The balance of an account is its `summary.accountBalance` (R20, R40). | R20, R40 | Review |
| R62 | **History changes behind a reader.** A transaction that was read may later be marked reversed, and an interest posting that was read may be reversed and made anew with another id and another amount (R33, R35). A position in the ids of transactions does not show either. The journal does: an undoing is new entries (R34). | R33 to R35 | Review |
| R63 | **The order of ids is not the order of dates** (R20, R27). A reader that wants history in order asks for it by date and does not take it from the ids. | R20, R27 | Review |
| R64 | **A read while an account is written to may not agree with itself** (R51). A reader that needs the balance and the transactions as one picture checks that they agree. | R51 | Review |
| R65 | **Differences in a parallel run** ([MG8](mg8-the-parallel-run.md)). Each was expected when this rule was written, and MG8 decided what becomes of it. Fineract rounds tax half to even, where ADR 0004 point 23 rounds a half away from zero (R16): allowed, with a margin of one minor unit (`AD7`). It books no tax that rounds to zero, and books interest of zero (R16, R19): no difference, because an amount of zero is the same as none (MG8 R24). It works out interest on a balance without the tax taken off (R18): allowed, by a formula over the tax that was withheld before the migration (`AD5`). Of the other rules of this spec, R15 and R88 give `AD6`, R35 gives `AD1`, and R23 gives `AD2`. | R15, R16, R18, R19, R23, R35 | Review |

### Documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R66 | **Documents.** `legacy/README.md` says: what a behaviour check is and that it writes; the second variable; that the checks are run against a baseline and what they leave behind; how to get the baseline back; and how long a run was seen to take. LG1 R4 says that the live checks of LG6 write and need the second variable. The amendments to ADR 0003, ADR 0004 and ADR 0005, and the other changes of the table at the end of this spec, are made when LG6 lands. | LG roadmap, item LG6 and section 9 | Review |

### The journal of one account

Added on 2026-12-22, for the Fineract adapter (CH9 R43).

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R67 | **The journal of one account.** `GET /journalentries` with `savingsId` and `glAccountId` gives the journal entries that name that savings account (`entityType` `SAVING`, with the account's id as `entityId`) on that GL account, and no other. With `orderBy=id` and `sortOrder=ASC` they come in the order of their ids. `offset` leaves out that many from the start, and `limit` gives at most that many: 1,000 were given at once, by a read of the baseline. An offset at the end or past it gives no entry, with the status `200`. `totalFilteredRecords` counts every entry the two filters match, whatever the offset and the limit. A `savingsId` that no account has gives no entry and a total of zero, not a refusal. A hold and a release add no entry (R41), and an undo adds one (R34). So the credits less the debits of these entries on Customer deposits are the account's `accountBalance` (R42), by one request and not one for each transaction. | CH9 R43; CH roadmap, principle 6 | Behaviour checks |
| R68 | **A journal entry names its transaction.** With `transactionDetails=true`, a journal entry of a savings transaction carries `transactionDetails`, with `transactionId`, the id of the savings transaction, which is the number after `S` in the entry's own `transactionId`, and `transactionType`, with the `code` the transaction itself has: `savingsAccountTransactionType.deposit`, `.withdrawal`, `.interestPosting` or `.withholdTax`. Without the parameter the member is not there. The entries that an undo adds (R34) carry the same `transactionDetails` as the first ones: the undo of a withdrawal added a credit on Customer deposits with the type of a withdrawal, and the posting and the tax that the undo made anew (R35) left a debit with the type of an interest posting and a credit with the type of a tax. Of the entries of one transaction on Customer deposits, the one with the lowest id is on the side R41 gives its kind, and the one an undo adds is on the other. | CH9 R43; CH roadmap, principle 6 | Behaviour checks |

### The external id of a transaction read by its id

Added on 2026-12-22, for the payments module's bookings (CH4 R42).

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R69 | **A transaction read by its id shows its external id.** `GET /savingsaccounts/{id}/transactions/{transaction id}`, with Fineract's own ids of the account and of the transaction, gives the transaction with the `externalId` it was sent with. An undone transaction is given with its `externalId` too, and with `reversed` true. A deposit that was sent with no `externalId`, and a transaction that Fineract made itself, such as an interest posting, are given with no member `externalId` at all. | CH4 R42; CH roadmap, principle 6 | Behaviour checks |

### What Fineract refuses of an account

Added on 2026-12-23, for the refusals of the backend port (CH10 R7 and R8).

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R70 | **An account that Fineract does not have.** A read of an account by an external id that no account has, a read of a transaction by its external id through such an account, a deposit and a withdrawal to it are each refused with the status `404`, the error code `error.msg.resource.not.found` and the entry `error.msg.saving.account.id.invalid`. The entry is not the one of R25, where the account is there and the transaction is not. | CH10 R8; CH roadmap, principle 6 | Behaviour checks |
| R71 | **A closed account takes no transaction.** A deposit and a withdrawal to a closed account are refused with the status `400`, the error code `validation.msg.validation.errors.exist` and the entry `error.msg.savingsaccount.transaction.account.is.not.active`, and nothing is booked. The entry's words are "not active". The account is still read, with `status.closed` true and `status.active` false, and a transaction that was booked on it before is still read by its external id. An account that holds money is closed with `withdrawBalance` true, which takes the balance off it first. | CH10 R8; CH roadmap, principle 6 | Behaviour checks |
| R72 | **A blocked account.** `POST /savingsaccounts/external-id/{account}` with the command `block`, `blockDebit` or `blockCredit`, and a `reasonForBlock`, blocks an account. `unblock`, `unblockDebit` and `unblockCredit` take the block off. On an account that is blocked, a deposit and a withdrawal are refused with the entry `error.msg.saving.account.blocked.transaction.not.allowed`. On one that is blocked for debits, a withdrawal is refused with the entry `error.msg.savings.account.debit.transaction.not.allowed`, and a deposit is booked. On one that is blocked for credits, a deposit is refused with the entry `error.msg.savings.account.credit.transaction.not.allowed`, and a withdrawal is booked. Each refusal has the status `403` and the error code `validation.msg.domain.rule.violation`, as a lack of money has (R9), and books nothing. The account stays active, and its read shows the block in `subStatus`: `block`, `blockDebit` or `blockCredit` is true. | CH10 R8; CH roadmap, principle 6 | Behaviour checks |

### What a bank with dirty data does

Added on 2026-12-30, for the bank that is migrated ([MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) R38).

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R73 | **A client identifier.** Fineract's code `Customer Identifier` has four values, and `POST /codes/{id}/codevalues` adds one. A second value of one name is refused, with the status `403` and `error.msg.code.value.duplicate.label`. `POST /clients/{id}/identifiers` with a `documentTypeId`, a `documentKey` and the `status` `Active` gives a customer an identifier. The key is any text of 1 to 50 characters, spaces and hyphens among them. A blank key is refused, with the status `400` and the entry `validation.msg.clientIdentifier.documentKey.cannot.be.blank`. A key of 51 characters is refused, with `403` and `error.msg.clientIdentifier.unknown.data.integrity.issue`. A second identifier of one type for one customer is refused, with `403`, `validation.msg.domain.rule.violation` and the entry `error.msg.clientIdentifier.type.duplicate`. The same key of the same type for a second customer is refused, with `403`, the same error code and the entry `error.msg.clientIdentifier.identityKey.duplicate`: `49091850` twice is refused, and `49-091-850` beside it is taken. A request without `status` is a failure, with the status `500` and no error code. `GET /clients/{id}/identifiers` lists a customer's identifiers, each with `documentType.name`, `documentKey` and `status`, and an empty array for a customer with none. It names the customer by Fineract's id: the same path with `external-id/{customer number}` is a failure with the status `404`. The read of a customer does not show its identifiers. A refused request uses up an id. | MG6 R38 | Behaviour checks |
| R74 | **A product's rate and its accounts.** `PUT /savingsproducts/{id}` with `nominalAnnualInterestRate` changes the rate of the product. An account keeps the rate with which it was opened, as its own `nominalAnnualInterestRate`, and earns at it for all its days. An account that is opened afterwards has the new rate. Two accounts on one product that each held 10,000.00 from 2026-11-01, one opened before a change from 3.65 to 4.38 and one after, were posted 30.00 and 36.00 for November. The rate of an account that is approved cannot be changed: `PUT /savingsaccounts/external-id/{account}` is refused, with the status `400` and the entry `validation.msg.savingsaccount.modify.not.in.submittedandpendingapproval.state`. | MG6 R38 | Behaviour checks |
| R75 | **A customer and an account dated long before.** Fineract takes a customer whose dates are before every business date the bank has had, back to the opening date of its office, and an account of that customer with such dates, and a deposit on it. A customer dated before the office was opened is refused, with the status `400` and the entry `error.msg.clients.activationDate.cannot.be.before.office.activation.date`. An account that is submitted before its customer's activation date is refused, with `400` and the entry `validation.msg.savingsaccount.summital.cannot.be.before.client.activation.date`. One `postInterest` posts every month since: an account on `SUSD` that held 1,000.00 from 2025-03-11 was posted 21 months of interest, each with its tax, by one request on 2026-12-06, in 0.7 seconds, with ids in no order (R20). | MG6 R38 | Behaviour checks |
| R76 | **The last active transaction date.** An account's `lastActiveTransactionDate`, in its read and in the list of accounts, is the `date` of its latest deposit or withdrawal that is not undone. An interest posting, a tax, a hold and a release do not move it. An account that has none of the two, because nothing was booked on it or because all of it was undone, shows the date on which it was activated. An account that was never activated has no such date. | MG6 R38 | Behaviour checks |
| R77 | **A blocked account, a hold, and what goes on.** On an account that is blocked, for all, for debits or for credits (R72), `postInterest` posts the interest and the tax, `calculateInterest` is answered, a hold is taken, and a hold is released. `close` of a blocked account is refused, with the status `400` and the entry `validation.msg.savingsaccount.account.is.in.blocked.state`. `close` of an account with a hold in place is refused, with `400` and the entry `validation.msg.savingsaccount.amount.is.on.hold.release.the.amount.to.continue`. `close` with `withdrawBalance` true of an account that holds nothing closes it and adds no transaction. | MG6 R38 | Behaviour checks |
| R78 | **A hold stops neither a back-dated transaction nor an undo.** On an account with a hold in place that was made on the business date, a deposit and a withdrawal dated earlier are booked, and an earlier deposit and an earlier withdrawal are undone, as long as the balance stays at zero or above at every transaction (R36). | MG6 R38 | Behaviour checks |
| R79 | **Interest posted to a closed account.** `postInterest` on an account that was paid out and closed (R23), when a month in which it held money has ended without a posting, posts that month's interest and withholds its tax, dated the first day of the next month. The account stays closed, and its balance is then the interest less the tax: 5.44 for an account that held 5,000.00 from 2026-11-20 at 4.38%. It takes no withdrawal (R71). A second `postInterest` changes nothing. Before the month has ended, `postInterest` on a closed account posts nothing (LG3). An advance sends `postInterest` to active accounts only (LG4 R10), so this happens when something asks for it. | MG6 R38 | Behaviour checks |
| R80 | **An account that was never approved.** An account that was created and not approved has the `status.id` 100 and the state `submitted.and.pending.approval`. It is in the list of accounts, with a balance of zero and no date in its `summary`. A deposit to it is refused as R71 says. `postInterest` on it is answered and posts nothing. | MG6 R38 | Behaviour checks |
| R81 | **The journal by date.** `GET /journalentries` with `orderBy=entry_date` and `sortOrder=DESC` gives the entries of the latest date first. Within one date they are in no order of their ids. `orderBy=entryDate` is a failure, with the status `500`. After the job `ACC_RBAL` has run, the entry of a GL account that is latest by date, and has the highest id among those of that date, carries the figure of Fineract's report `Trial Balance Table` as its running balance: this held for each of the eight GL accounts with an entry, in a bank where on four of them the entry with the highest id was not the latest by date. It makes R43 a rule for every GL account. | MG6 R38 | Behaviour checks |

Two more were seen by hand on 2026-12-30, in the form of R46 to R53:

| Id | Rule | Why no check |
|---|---|---|
| R82 | **A balance written into Fineract's database is served.** After `account_balance_derived` of an account was set to -37.50, the read of the account and the list of accounts gave `accountBalance` and `availableBalance` as `-37.500000`, at once and without a restart. A balance set to 4,919.204 was given as `4919.204000`. Nothing else of the account changed: its transactions and its `interestNotPosted` were as before. A hold on the account was refused, with the status `400` and the entry `validation.msg.savingsaccount.insufficient.balance`, and a block was taken. An advance with no interest due left both balances. | a check does not write to Fineract's database (R4). The live checks of MG6 hold it on a migration bank. |
| R83 | **Fineract works a written balance out again.** On four accounts whose balance had been set to -37.50: `calculateInterest` on one, `postInterest` on one and a deposit of 1.00 on one each left the balance that the account's transactions give, 7,970.95, 12,250.61 and 2,795.46, with no word of the change. The fourth, which got a hold that was refused and a block, kept -37.50. | as R82, and after it the bank is not what `rebuild` built. |

### What an extract needs of an account's interest

Added on 2026-12-30, for the extract ([MG4](mg4-the-extract.md) R15).

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R84 | **`calculateInterest` where there is nothing to bring up.** `POST /savingsaccounts/{id}?command=calculateInterest` is answered with the status `200` on every account it was tried on, and adds no transaction and no journal entry on any. On an active account on a savings product that never held money, and on an active account on a corporate product that holds money, `interestNotPosted` stays zero and the account still has no `lastInterestCalculationDate`. On an account whose figure is as at the business date already, a second request leaves the figure and the date as they are. An account that is paid out and closed (R23) shows the interest that it earned up to its closing date, with that date as its `lastInterestCalculationDate`: `99-0001-0000176-000`, which showed 6.82 as at 2026-12-03, was closed on 2026-12-06 and then showed 11.26 as at 2026-12-06. `calculateInterest` on a closed account is answered and changes nothing. | MG4 R15 | Behaviour checks |

Two more were seen by hand on 2026-12-30, in the form of R46 to R53:

| Id | Rule | Why no check |
|---|---|---|
| R85 | **A figure of interest stays when the business date moves.** On a default bank whose business date was 2026-12-06, after one of its accounts had been closed for R84, `calculateInterest` was sent to each of the 157 accounts that were active, one at a time, in 33 seconds. Of the 151 on a savings product, the 146 that had held money then showed 2026-12-06, where 74 had shown 2026-12-01, 11 the 2nd, 19 the 3rd, 17 the 4th and 25 the 5th. One of them showed a figure of zero as at that date: it holds 0.10. The five that never held money, and the six on a corporate product, showed no date. Then `ACC_RBAL` was run and the business date was moved to 2026-12-07. The `summary` of every account was what it was before the move: each figure was as at 2026-12-06, the date that had just been closed. On a default bank that was built again, an active account whose whole balance was withdrawn on 2026-12-06 was asked on 2026-12-07: it holds nothing, and showed the figure that it had, 2.46, as at 2026-12-07. | A check does not move the business date (R6). |
| R86 | **The running balance of a GL account, read from the GL account, is cut.** `GET /glaccounts/{id}?fetchRunningBalance=true` answered `"organizationRunningBalance":2421927` for `2010-NZD` and `2420695` for `1010-NZD`, where the entries of R81 carry 2,421,927.74 and 2,420,695.73. The fraction is gone. A reader that wants the balance of a GL account takes it from a journal entry, as R81 says, or from Fineract's report. | Nothing in the repository sends this request. |

### A year of 366 days

Added on 2027-01-01, for the parallel run ([MG8](mg8-the-parallel-run.md) R30).

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R87 | **A day of a year of 366 days is one of 365.** Fineract counts the 29th of February as a day like any other, and a day of such a year pays what a day of any year pays: the rate over 365, as the products of the legacy bank say (LG2 R8). An account on `SNZD` that held 10,000.00 from 2024-02-01 was posted 29.00 for February 2024, which is 29 days of 1.00. It would have been 28.92 had a day been one of 366. March 2024 followed with 31.09, which is 10,029.00 for 31 days (31.0899), and the last of the 34 postings was dated 2026-12-01. The new core counts its days in the same way (PE1 R14), so the two cores do not differ across a 29 February. The dates of this check lie outside those of R3, as those of the check of R75 do. | LG2 R8, "What these rules do not see" | Behaviour checks |

### Interest on interest that was not rounded

Added on 2027-01-02, for the margin of `AD6` ([MG8](mg8-the-parallel-run.md) R25 and R26).

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R88 | **What rounding takes off goes on earning.** Interest of an earlier month earns interest (LG2 R7), and Fineract counts it there as it was before it was rounded, not as it was posted. The balance that a day's interest is worked out on is the deposits less the withdrawals, and the interest of every earlier month with all its decimals. So what the rounding of a posting took off, or put on, is never lost: it is not in the account's balance, and it earns. An account on `SNZD` that held 3,417.74 from 2026-10-01 earned 10.594994 in October and was posted 10.59. For November it was posted 10.29: 3,428.334994 for 30 days is 10.285004982, where the balance of 3,428.33 would give 10.28499 and a posting of 10.28. One that held 15,104.84 earned 46.825004 and was posted 46.83, and for November 45.45: 45.454995012, and not the 45.45501 that would round to 45.46. The difference in one month is small: for 31 days at 3.65%, at most 0.0016 of a minor unit for each posting that came before. So a posting is another amount only when the exact sum is that near to a half. The rule was found on the extracts of the two baselines, where it gives each of the 651 interest postings to the minor unit, and a calculation on the balance as it was posted gives 650. The one that differs is of an account with 17 postings, `99-0001-0002593-000`. The new core works interest out on the balance, which has the interest as it was paid (ADR 0009 point 8). | ADR 0009 point 8; MG8 R25 and R29 | Behaviour checks |

What this spec takes from Fineract as seen. Everything in the rules R9 to R66 was seen on 2026-12-20, on the pinned image, through its API, on a baseline that `rebuild` had built: its business date was 2026-12-06. The baseline was backed up with `backup` before the first write. Every write was made on a customer and an account opened for the purpose, dated in the past as R6 says, with three exceptions, each named in its rule: the business date was moved (R46), a GL account was named for transfers (R50), and `calculateInterest` was sent for one account of the generator (R48). The two check products were made, and the jobs `SA_PINT` and `ACC_RBAL` were started, as R5, R22 and R43 say. The requests were sent by hand, by scripts that are not in the repository. Afterwards the baseline was put back with `restore`, and its control report had the SHA-256 that the live check of LG5 holds. Where a rule repeats what an earlier spec saw and it was not seen again on that day, the rule says so: the two tax figures of LG2 in R16. A behaviour check of R16 has made those two since. R67 and R68 were seen on 2026-12-22, on the same image: by reads of a baseline, and, for what an undo adds, by their checks. What R28 says of a key on a `GET` was seen again on that day, by its check. The baseline was backed up before those checks and put back after them, and its control report was the same text before and after. R69 was seen on 2026-12-22 as well, on the same image, by two reads of a baseline and then by its check, with the same backup before and the same comparison after. R70 to R72 were seen on 2026-12-23, on the same image: the two reads of R70 on a baseline, and the rest by their checks, again with a backup before and the comparison after.

What these rules do not see:

- **Why.** Fineract's source was not read (LG roadmap, section 7, row 14). Each rule says what Fineract did, and none says how. Why interest is worked out without the tax (R18), why `reverse` fails (R39) and why an undo of a hold leaves the money held (R38) are not known.
- **The informal check's own cases.** Its data were thrown away. Which halves it saw "rounded up", and what led to the wrong balance after a `reverse`, cannot be compared with what was seen here. Its Fineract may have had other settings.
- **Other settings.** Every rule is for the legacy bank's settings (LG2 R7 to R10): `rounding-mode` 6, `allow-backdated-transaction-before-interest-posting` on, interest on the daily balance over 365 days, compounded and posted monthly, cash accounting. Another rounding mode, a Fineract that refuses a transaction dated before an interest posting, daily compounding and accrual accounting were not tried here.
- **USD.** Every check is in NZD. The products in USD differ from those in NZD by their rate and their GL accounts alone (LG2).
- **A key whose first try never answered.** What a repeat gets when Fineract stopped half way through the first try was not tried. Nor was a key on any write but a deposit, a withdrawal and a transfer.
- **`postInterestValidationOnClosure`.** Fineract's description of its API names this field of `close`. LG3 closed without it, and the try behind R23 sent it as false: both left the interest. It was not tried with the value true.
- **More of `reverse`.** A reverse of a withdrawal with no posting after it, a second reverse, and an undo of a reversed transaction were not tried: nothing sends `reverse` (R54).
- **An undo of a transfer**, and what the journal shows of one.
- **Two reasons at once.** What Fineract says of a withdrawal that a blocked account does not cover either, and of a block on an account that is closed, was not tried. Nor was a block for debits together with one for credits, or on an account that was never activated. What such an account does with a deposit and with `postInterest` is R80.
- **Races.** R10 and R31 say what was seen in a few tries on one machine. R51 and R52 cannot be made to happen. None of the four is proof of what Fineract does under load.
- **A larger bank, and time.** The first 78 checks open about 80 accounts and send several hundred requests. A run of the first 68 took about two and a half minutes on a baseline, and 2 minutes 19 seconds a second time on the same Fineract. A run of 72 took 2 minutes 37 seconds, a run of 73 took 2 minutes 42 seconds, and a run of the 78 took 2 minutes 55 seconds, all three on a Fineract that earlier runs had written to (`legacy/README.md`). How the time grows with a larger bank was not tried.
- **Another Fineract.** Every rule is for the two pinned images (LG1 R6).
- **A long journal.** R67 was tried on an account with five entries, and read on an account of the baseline with 65. How long a read takes at a high offset, and whether an entry of a transaction that is booked while the journal is read can show at a place before one already read, were not tried (R52).

## Routes and wire shapes

These are Fineract's routes and shapes, not the bank's. They are what Fineract 1.16.1 sent on 2026-12-20. Paths are below the base address of LG1 R9. An error body has the shape LG1 gives. The requests that open a customer and an account, book a deposit, a withdrawal, a hold and a release, and close an account are in LG3. `postInterest` and the requests of a job are in LG4. Fineract's report is in LG5.

What a check sends beyond those:

| Request | Body sent | Body of the answer |
|---|---|---|
| `POST /savingsaccounts/external-id/{account}/transactions/external-id/{id}?command=undo`, and the same with the transaction's id in place of `external-id/{id}` | `{}` | `{"officeId":1,"clientId":147,"savingsId":180,"resourceId":180}`. The `resourceId` is the account's id. |
| The same two routes with `?command=reverse` | `{}` | `{"officeId":1,"clientId":148,"savingsId":181,"resourceId":1781}`. The `resourceId` is the id of the added transaction. |
| `POST /codes/{id}/codevalues`, `POST /clients/{id}/identifiers`, `PUT /savingsproducts/{id}`, and `POST /savingsaccounts/external-id/{account}?command=postInterest` | As [MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) gives them, "Routes and wire shapes" (R73, R74, R79). | As MG6 gives them. |
| `POST /savingsaccounts/external-id/{account}?command=calculateInterest` | `{}` | `{"officeId":1,"clientId":159,"savingsId":192,"resourceId":192}` |
| `POST /savingsaccounts/external-id/{account}?command=close` | `{"closedOnDate":"2026-12-06","withdrawBalance":true,"dateFormat":"yyyy-MM-dd","locale":"en"}` | An object with `savingsId` and `changes` (LG3). |
| `POST /savingsaccounts/external-id/{account}/transactions?command=deposit`, with the header `Idempotency-Key: CHK-K-1a2b3c4d` | As LG3 gives it. | As LG3 gives it. A repeat has the same body and the header `x-served-from-cache: true`. |
| `POST /accounttransfers` | `{"fromOfficeId":1,"fromClientId":162,"fromAccountType":2,"fromAccountId":212,"toOfficeId":1,"toClientId":163,"toAccountType":2,"toAccountId":213,"transferDate":"2026-12-06","transferAmount":100,"transferDescription":"check","dateFormat":"yyyy-MM-dd","locale":"en"}` | In the legacy bank, the refusal of R45. |
| `POST /savingsproducts` | The body of `SNZD` (LG2) with the name, the short name and the one field of R5. | `{"resourceId":5}` |

What a check reads beyond those:

| Request | Body of the answer, as far as a check reads it |
|---|---|
| `GET /savingsaccounts/external-id/{account}/transactions/external-id/{id}`, and the same with the transaction's id | One transaction, shown below. |
| `GET /savingsaccounts/external-id/{account}?associations=transactions` | The account as LG3 gives it, with `transactions`, an array of transactions as below, the added transaction of a `reverse` among them. |
| `GET /journalentries?transactionId=S1765&orderBy=id&sortOrder=ASC&runningBalance=true` | `{"totalFilteredRecords":4,"pageItems":[ … ]}`. An entry is shown below. |
| `GET /journalentries?glAccountId=3&orderBy=id&sortOrder=DESC&limit=1&runningBalance=true` | The same shape: the entry with the highest id of the GL account, which LG5 R15 reads (R43). |
| `GET /journalentries?glAccountId=3&fromDate=2026-12-06&toDate=2026-12-06&dateFormat=yyyy-MM-dd&locale=en&orderBy=id&sortOrder=DESC&limit=1&runningBalance=true` | The same shape: the entry with the highest id among those of one date. |
| `GET /jobs/short-name/COM_PURG`, and `SA_PINT` | A job as LG4 gives it: `active` false. A run that ended well has no `jobRunErrorMessage` in its `lastRunHistory`. |
| `GET /clients/external-id/{customer}` | The customer as LG3 gives it: `activationDate`, and `timeline` with `submittedOnDate`. |
| `GET /savingsaccounts/external-id/{account}`, with the header `Idempotency-Key: CHK-K-1a2b3c4d` | The account as LG3 gives it, without the header `x-served-from-cache` (R28). |
| `GET /configurations/name/purge-processed-commands-older-than-days` | One setting, in the shape of an entry of `GET /configurations` as LG2 gives it: `enabled` false and `value` 30. |
| `GET /financialactivityaccounts` | An array of the financial activity mappings: empty in the legacy bank (R45). |
| `GET /journalentries?savingsId=245&glAccountId=3&orderBy=id&sortOrder=ASC&offset=0&limit=200` | `{"totalFilteredRecords":9,"pageItems":[ … ]}`: the entries of one account on one GL account, by id (R67). With an offset at the end or past it, and for a `savingsId` no account has, `pageItems` is empty. |
| The same with `&transactionDetails=true` | The same, and each entry has `transactionDetails`, shown below (R68). |
| `GET /savingsaccounts/245/transactions/1765` | One transaction, shown below, with Fineract's own ids in the path. The member `externalId` is missing when the transaction has none (R69). |
| `POST /savingsaccounts/external-id/{account}?command=close`, with `{"closedOnDate":"2026-12-06","withdrawBalance":true,"paymentTypeId":1,"dateFormat":"yyyy-MM-dd","locale":"en"}` | The account is closed, with a withdrawal of its balance (R71). |
| `POST /savingsaccounts/external-id/{account}?command=block`, `blockDebit` or `blockCredit`, with `{"reasonForBlock":"Check"}` | `changes.subStatus` shows the block (R72). |
| `POST /savingsaccounts/external-id/{account}?command=unblock`, `unblockDebit` or `unblockCredit`, with `{}` | The block is taken off (R72). |

A transaction that was undone, as read by its id. One that a `reverse` added has `"reversed": false`, `"isReversal": true` and the original's id as its `originalTransactionId`:

```json
{
  "id": 1765,
  "transactionType": { "id": 1, "code": "savingsAccountTransactionType.deposit", "value": "Deposit" },
  "entryType": "CREDIT", "accountId": 180, "externalId": "CHK-T-bdc4a3e9-2",
  "date": [2026, 11, 11], "submittedOnDate": [2026, 12, 6],
  "amount": 5000.000000, "runningBalance": 0,
  "reversed": true, "isReversal": false, "originalTransactionId": 0, "releaseTransactionId": 0
}
```

The kinds a check meets beyond LG3's four have the codes `savingsAccountTransactionType.interestPosting` and `savingsAccountTransactionType.withholdTax`.

A journal entry. The two entries of a withdrawal of 300.00, and the two that its undo added, differ in `id`, `glAccountCode` and `entryType` alone. The code of a debit is in Fineract's spelling:

```json
{
  "id": 3525, "glAccountId": 3, "glAccountCode": "2010-NZD",
  "transactionDate": [2026, 11, 5], "submittedOnDate": [2026, 12, 6],
  "entryType": { "id": 2, "code": "journalEntrytType.debit", "value": "DEBIT" },
  "amount": 300.0, "currency": { "code": "NZD" },
  "transactionId": "S1981", "manualEntry": false, "reversed": false,
  "entityType": { "id": 2, "code": "productType.saving", "value": "SAVING" }, "entityId": 222,
  "runningBalanceComputed": false, "organizationRunningBalance": 0.0
}
```

A journal entry read with `transactionDetails=true`, as far as a check reads it: the entry of a deposit of the baseline. A deposit and a withdrawal carry `paymentDetails`, and an interest posting and a tax do not. The entry that the undo of a withdrawal added had `"transactionId": "S2068"`, the `entryType` `CREDIT`, and in its `transactionDetails` the `transactionId` 2068 and the code `savingsAccountTransactionType.withdrawal`:

```json
{
  "id": 44, "glAccountId": 3, "glAccountCode": "2010-NZD",
  "transactionDate": [2026, 11, 1], "submittedOnDate": [2026, 11, 1],
  "entryType": { "id": 1, "code": "journalEntryType.credit", "value": "CREDIT" },
  "amount": 4731.810000, "currency": { "code": "NZD" },
  "transactionId": "S25", "manualEntry": false, "reversed": false,
  "entityType": { "id": 2, "code": "productType.saving", "value": "SAVING" }, "entityId": 8,
  "transactionDetails": {
    "transactionId": 25,
    "paymentDetails": { "id": 44, "paymentType": { "id": 1, "name": "Money Transfer" } },
    "transactionType": { "id": 1, "code": "savingsAccountTransactionType.deposit", "value": "Deposit" }
  }
}
```

The failure of a `reverse` (R39). The status is `500`, and the body has no `userMessageGlobalisationCode`:

```json
{ "timestamp": "2026-12-20T07:58:03.199Z", "status": 500, "error": "Internal Server Error", "path": "/fineract-provider/api/v1/savingsaccounts/external-id/CHK-A-56cd7918/transactions/external-id/CHK-T-ab17283f-2" }
```

Refusals the checks meet. Where the table gives an entry, the error code at the top is `validation.msg.validation.errors.exist`, unless it is named:

| Request | Status | Error code or entry |
|---|---|---|
| A withdrawal that the balance, or the available balance, does not cover | `403` | `validation.msg.domain.rule.violation`, with the entry `error.msg.savingsaccount.transaction.insufficient.account.balance` |
| A transaction with an external id in use | `403` | `error.msg.data.integrity.issue` |
| A request with a key of 51 characters | `403` | `error.msg.data.integrity.issue` |
| A second customer, and a second account, with an external id in use | `403` | `error.msg.client.duplicate.externalId`, and `error.msg.savingsaccount.unknown.data.integrity.issue` |
| A write to an account that another request is writing to | `409` | `error.msg.platform.service.query.conflict`, with no entry |
| A transaction dated after the business date | `400` | The entry `error.msg.savingsaccount.transaction.in.the.future` |
| A transaction dated before the account's activation | `400` | The entry `error.msg.savingsaccount.transaction.before.activation.date` |
| A transaction of zero or less | `400` | The entry `validation.msg.savingsaccount.transaction.transactionAmount.not.greater.than.zero` |
| A deposit without a `paymentTypeId` | `400` | The entry `validation.msg.savingsaccount.transaction.paymentTypeId.cannot.be.blank` |
| A customer dated after the business date | `400` | The entries `error.msg.clients.submittedOnDate.in.the.future` and `error.msg.clients.activationDate.in.the.future` |
| An account submitted after the business date | `400` | The entry `validation.msg.savingsaccount.summital.cannot.be.a.future.date` |
| `approve` of an account that is approved | `400` | The entry `validation.msg.savingsaccount.approval.not.in.submittedandpendingapproval.state` |
| `close` of an account with a balance | `400` | The entry `validation.msg.savingsaccount.close.results.in.balance.not.zero` |
| An undo that would take a later balance below zero | `400` | The entry `validation.msg.savingsaccount.undotransaction.results.in.balance.going.negative` |
| A hold dated before the account's latest transaction | `400` | The entry `validation.msg.savingsaccount.date.validation.msg.date.can.not.be.before.last.transaction.date` |
| A second release of one hold | `400` | The entry `validation.msg.savingsaccount.amount.validation.msg.amount.is.not.on.hold` |
| A transaction read by an external id that none has | `404` | `error.msg.resource.not.found`, with the entry `error.msg.saving.account.trasaction.external.id.invalid` |
| A transaction read by its external id through another account | `404` | `error.msg.resource.not.found`, with the entry `error.msg.saving.account.trasaction.id.invalid` |
| A transfer between two savings accounts | `404` | `error.msg.resource.not.found`, with the entry `error.msg.financialActivityAccount.not.found` |

## Test list

All checks are in `Tooling.Tests`, beside the live checks. Each is a test of its own, opens what it needs, and depends on no other check and on no order. A check asserts a refusal by its status and its error codes, and never by a text (LG1 R17).

Each check starts as R2 and R3 say. Unless a check says otherwise, "an account" is a new check account on `SNZD`, of a new check customer, both dated 2026-11-01, and a transaction carries a new external id.

### R1 to R8 The ground of the checks

- Without `MYBANK_LEGACY_TEST_FINERACT` every behaviour check is reported as skipped, with a reason that names that variable.
- With it, and without `MYBANK_LEGACY_TEST_FINERACT_WRITES`, every behaviour check is reported as skipped, with a reason that names the second variable and says that the check writes. The same when the second variable holds anything but `yes`.
- A check customer and a check account dated 2026-11-01 are created, with the external ids of R4. The account is active, its `timeline` has the three dates 2026-11-01, and the customer's activation date and the `submittedOnDate` of its `timeline` are 2026-11-01 (R12).
- `K5NZ` and `KMNZ` are found or created, and each then differs from `SNZD` in its name, its short name and its one field alone (R5).
- No automated test shows R3's refusal of a business date outside December 2026, R4's limits or R7. R4 is for review: the checks are read for what they send. R3 and R7 are shown by hand, below.

### R9 and R10 Errors and concurrent writes

- **Lack of money and a broken constraint have one status.** On an account that holds a deposit of 10.00, a withdrawal of 50.00, and a second deposit with the external id of the first: both `403`, the first with `validation.msg.domain.rule.violation` and its entry, the second with `error.msg.data.integrity.issue`.
- **Concurrent writes.** Twelve deposits of 1.00 are sent to one account at the same moment. Every response is an answer, or the refusal `409` with `error.msg.platform.service.query.conflict` and no entry. At least one is an answer. The account then holds as many transactions as there were answers, and its balance is that many times 1.00. Meanwhile the check reads the account with its transactions in a loop, and writes to its output how many responses were refused and how many reads showed a balance that is not the sum of the transactions listed. It asserts nothing about either number (R51).

### R11 and R12 Dates

- A deposit dated 2026-11-05 on an account is answered. Read back, its `date` is 2026-11-05 and its `submittedOnDate` is the business date.
- A deposit dated the day after the business date is refused, with `400` and the entry of R11. So is one dated 2026-10-31, the day before the account's activation, with its entry.
- A customer dated the day after the business date is refused, with `400` and both entries of R12. An account submitted on that date, for a check customer, is refused with its entry.

### R13 and R14 Amounts

- On an account dated 2026-12-01, deposits dated 2026-12-02 of 10.005, 10.015, 10.025, 7.1249999, 0.004 and 0.005 are each answered. Read back in the order of their ids, their amounts are 10.00, 10.02, 10.02, 7.12, 0.00 and 0.00, and the balance is 37.16.
- A deposit of `"12.34"`, sent as JSON text, is answered and is read back as 12.34.
- A deposit of 0 and a deposit of -5 are refused, with `400` and the entry of R14.
- In the exact text of the search, of the first transaction read by its id, and of the account, every one of `amount`, `runningBalance`, `accountBalance`, `availableBalance` and `interestNotPosted` is a number with six decimal places.

### R15 to R18 Rounding, tax and the balance interest is worked out on

- **The halves of interest.** For each row of the table of exact halves: an account on the row's product, dated the row's date, with one deposit of the row's balance on that date, and `postInterest`. The interest posting dated 2026-12-01 has the row's posted amount. A row that posts 0.00 has a posting of zero.
- **Tax.** The accounts of the six `SNZD` rows have tax of none, none, 0.01, 0.02, 0.11 and 0.44, in the order of the table: "none" is no transaction "Withhold Tax" at all. An account with 80.00 from 2026-11-06 has interest of 0.20 and tax of 0.04. One with 400.00 from 2026-11-06 has 1.00 and 0.18. These two are the halves LG2 saw (R16).
- **In multiples of.** An account on `KMNZ` with deposits of 10,000.00, 12.34, 7.50 and 2.49 dated 2026-11-01: each is read back as sent, and after `postInterest` the interest is 30.07 and the tax 5.26.
- **Interest does not see the tax.** An account dated 2026-10-01 with one deposit of 10,000.00 on that date, and one `postInterest`: an interest posting of 31.00 and a tax of 5.42, both dated 2026-11-01, and an interest posting of 30.09 and a tax of 5.27, both dated 2026-12-01. The balance is 10,050.40. This check also holds R16's half that goes down, and R19's two months by one request.

### R19 to R23 Interest

- **One month.** An account with 10,000.00 from 2026-11-01, and `postInterest`: one "Interest posting" of 30.00 and one "Withhold Tax" of 5.25, both dated 2026-12-01, with no external id and the business date as `submittedOnDate`. A second `postInterest` is answered and adds nothing.
- **Nothing earned.** An account on `SNZD` with no transaction, and `postInterest`: one interest posting of zero, no tax, and no journal entry under its `transactionId`. An account on `CNZD` with 10,000.00 from 2026-11-01, and `postInterest`: no transaction beside the deposit.
- **Running balances.** On the account of "Interest does not see the tax": the running balance beside the interest posting of 2026-11-01 is 10,031.00 and beside its tax 10,025.58, and those of 2026-12-01 are 10,055.67 and 10,050.40, whatever the ids of the four are (R20).
- **Interest not yet posted.** After the `postInterest` of "One month", the account's `interestNotPosted` is 10,030.00 times 0.0001 times the days from 2026-12-01 to the business date, both counted, rounded half to even, and its `lastInterestCalculationDate` is the business date. `calculateInterest` is answered, and the account then has the same transactions, the same balance and the same two figures (R21).
- **As at the business date after a write.** On an account, after a deposit of 10,000.00 dated 2026-11-01 its `lastInterestCalculationDate` is the business date, and after a withdrawal of 100.00 dated 2026-11-02 it is the business date (R21).
- **The job.** An account with 10,000.00 from 2026-11-01. The check starts `SA_PINT` and waits for its run to end, as an advance waits for `ACC_RBAL` (LG4 R11). The run has the `status` `success` and no error message. The account has no transaction beside its deposit. `SA_PINT` is not active. A `postInterest` then posts 30.00 and 5.25 (R22).
- **Closing.** An account with 10,000.00 from 2026-11-01. `close` without `withdrawBalance` is refused, with `400` and the entry of R23. `close` with `withdrawBalance` true, dated the business date, is answered: the account is closed, it has a withdrawal of 10,000.00 dated the business date and no interest posting, and its `interestNotPosted` is above zero.

### R24 to R32 External ids and the key

- **Unique among all accounts.** A deposit with the external id `X` on one account is answered. A second deposit with `X` on that account, a deposit with `X` on another account, and a hold with `X` are each refused, with `403` and `error.msg.data.integrity.issue`. Neither account has a transaction more.
- **Read by external id.** The first deposit is read by `X` through its account. Through the other account, and by an external id that none has, the read is refused with `404` and the entries of R25.
- **One series, with gaps.** The next deposit on the second account has an id higher by more than one than the first deposit's (R27).
- **An undone transaction keeps its id.** After an undo of the first deposit it is still read by `X`, with `reversed` true, and a new deposit with `X` is refused as before (R26).
- **A repeat.** A deposit of 7.00 with a key is answered. The same request again has the same status and the same body, byte for byte, and the header `x-served-from-cache: true`. So has a deposit of 9,999.00 on another date under that key. The account's balance is 7.00.
- **A key on a `GET`.** An account with a deposit of 7.00 is read with a new key: the status `200`, not from the cache, and a balance of 7.00. After a deposit of 5.00, the same read with the same key: `200`, not from the cache, and a balance of 12.00. A deposit of 1.00 under that key is answered, not from the cache, and the balance is 13.00 (R28).
- **What a key belongs to.** That key with a deposit to another account: the first answer again, from the cache, and the other account holds nothing. That key with a withdrawal of 1.00 from the first account: an answer that is not from the cache, and a balance of 6.00. A deposit with a key of 50 characters is answered. One with a key of 51 is refused, with `403` and `error.msg.data.integrity.issue`, and books nothing.
- **A refusal is remembered.** A withdrawal of 50.00 with a key, from an account that holds nothing: refused for lack of money. After a deposit of 500.00, the same request with the same key: the same refusal, from the cache, and a balance of 500.00. The same request without a key is answered.
- **Three at once.** Three deposits of 3.00 with one key are sent to one account at the same moment. Each response has the status `200` and names the same transaction, at least two have `x-served-from-cache: true`, and the balance has risen by 3.00.
- **Keys are kept.** `COM_PURG` is not active, and the setting `purge-processed-commands-older-than-days` is not enabled and has the value 30.

### R33 to R39 Changing history

- **An undo, and the posting made anew.** An account with 10,000.00 on 2026-11-01, 5,000.00 on 2026-11-11 and a withdrawal of 2,000.00 on 2026-11-21; `postInterest`; a deposit of 100.00 on 2026-12-03. The interest is 38.00, the tax 6.65 and the balance 13,131.35. The deposit of the 11th is undone. The answer's `resourceId` is the account's id. The deposit has its id, its date, its amount and its external id, `reversed` true, `isReversal` false and a running balance of zero. The posting of 38.00 and the tax of 6.65 are reversed, with their ids. A posting of 28.00 and a tax of 4.90 are there, dated 2026-12-01, with new ids and the business date as `submittedOnDate`. The balance is 8,123.10. No transaction was added but those two. A second undo is answered and changes nothing.
- **The journal of an undo.** In that account, the deposit of the 11th, the posting of 38.00 and the tax of 6.65 each have four journal entries: the two of R41, and two with higher ids and the sides exchanged, dated as the first two, with the business date as `submittedOnDate`. None is marked `reversed` (R34).
- **A back-dated transaction before the posting.** On the same account, a deposit of 3,000.00 dated 2026-11-05: the posting of 28.00 and its tax are reversed, a posting of 35.80 and a tax of 6.26 are there, and the balance is 11,129.54. Then a deposit of 50.00 dated 2026-12-02: no posting changed, and the balance is 11,179.54.
- **The journal explains the account.** For that account at the end: over the journal entries of all its transactions, the credits less the debits on `2010-NZD` are 11,179.54 (R42).
- **What is not rewritten.** On an account on `CNZD`, a deposit of 100.00 on 2026-11-01 and a withdrawal of 80.00 on 2026-11-02. An undo of the deposit is refused, with `400` and the entry of R36. A withdrawal of 50.00 dated 2026-11-01 is refused for lack of money.
- **An interest posting undone.** The account of "One month" again, on a new account. The interest posting is undone: it is reversed, the tax is not, `totalInterestPosted` is zero and `totalWithholdTax` 5.25, and the balance is 9,994.75. `postInterest`: a new posting of 30.00 and a second tax of 5.25, `totalWithholdTax` 10.50, the balance 10,019.50. The first tax is undone: the balance is 10,024.75 (R37).
- **A hold undone.** On an account on `CNZD` with 100.00, a hold of 5.00 dated the business date is undone. The hold is reversed, `savingsAmountOnHold` is 5.00 and the available balance 95.00. The hold is released: the available balance is 100.00, and the release is listed with `reversed` true (R38).
- **`reverse` with a posting after.** An account with 10,000.00 on 2026-11-01 and 5,000.00 on 2026-11-11; `postInterest`, which posts 40.00 and withholds 7.00; a deposit of 700.00 on 2026-12-03. A reverse of the deposit of the 11th is a failure with the status `500`, which the client reports as the kind unexpected (LG1 R16). The account then has the transactions, the balance and the figures it had.
- **`reverse` with no posting after.** On an account made as for the case before, the deposit of 700.00 is reversed. The answer's `resourceId` is a new id. The deposit of 700.00 is reversed. The transaction with the new id is read by that id, with the amount 700.00, the date 2026-12-03, `isReversal` true, `originalTransactionId` the deposit's id and no external id. It is among the account's `transactions`, and not in the search. The deposit has four journal entries, and the added transaction none. The balance is 15,033.00.

### R40 Holds

- On an account on `CNZD` with one deposit of 21.00, a hold of 5.00 dated the business date: listed as `onHold`, with the `entryType` `DEBIT` and a running balance of 16.00; `accountBalance` 21.00, `availableBalance` 16.00, `savingsAmountOnHold` 5.00; no journal entry. A deposit of 10.00: its running balance is 26.00, and the balance is 31.00. A withdrawal of 30.00 is refused for lack of money. A hold dated 2026-12-02 is refused, with `400` and its entry. The hold is released: a `release` with the `entryType` `CREDIT` and a running balance of 31.00, the hold names it in `releaseTransactionId`, and the available balance is 31.00. A second release is refused, with `400` and its entry.

### R41 to R43 The GL

- **What a transaction books.** On the account of "One month": the deposit has a debit on `1010-NZD` and a credit on `2010-NZD`; the interest posting a debit on `5010-NZD` and a credit on `2010-NZD`; the tax a debit on `2010-NZD` and a credit on `2030-NZD`; each of the amount of its transaction, dated its date, in NZD. A withdrawal of 300.00 on it has a debit on `2010-NZD` and a credit on `1010-NZD`.
- **Running balances after a back-dated entry.** On an account on `CNZD`, a deposit of 10.00 dated the business date, and then a deposit of 20.00 dated 2026-11-05. The two journal entries of the second have `runningBalanceComputed` false. The check starts `ACC_RBAL` and waits for its run to end. For `2010-NZD`, with `F` the figure of Fineract's report `Trial Balance Table` up to the business date: the entry with the highest id is dated 2026-11-05, has `runningBalanceComputed` true and a running balance that is not `F`; and among the entries of the latest date, the one with the highest id has the running balance `F`.

### R44 and R45 Customers, accounts and transfers

- A second customer with a check customer's external id, and a second account with a check account's, are refused, with `403` and the error codes of R44. `approve` of a check account that is active is refused, with `400` and its entry. A deposit without a `paymentTypeId` is refused, with `400` and its entry.
- A transfer of 100.00 between two check accounts on `CNZD`, the first of which holds 1,000.00, is refused, with `404`, `error.msg.resource.not.found` and the entry of R45. Neither account has a transaction more. When Fineract's list of financial activity mappings is not empty, the check fails and says that the legacy bank has a mapping that LG2 does not load.

### R67 and R68 The journal of one account

- **The journal of one account.** On an account on `CNZD`: deposits of 100.00, 200.00 and 300.00 dated 2026-11-01 to 2026-11-03, a withdrawal of 50.00 dated 2026-11-04, a hold of 10.00 dated the business date, its release, and an undo of the deposit of 200.00. Read with the account's `savingsId` and the `glAccountId` of `2010-NZD`, by id, with a limit of 200: `totalFilteredRecords` is 5, and the five entries are, in the order given, credits of 100.00, 200.00 and 300.00 and debits of 50.00 and 200.00. Their ids rise. Each has the `entityType` `SAVING`, the account's id as `entityId` and the GL account asked for. The credits less the debits are the account's `accountBalance`. Each offset from 0 to 6 with a limit of 2 gives the entries of those places, none from 5 on, and a total of 5. A `savingsId` of 999,999,999 gives no entry and a total of 0 (R67).
- **An entry names its transaction.** An account with 10,000.00 on 2026-11-01 and a withdrawal of 2,000.00 on 2026-11-21, and `postInterest`. Its journal on `2010-NZD`, read with `transactionDetails=true`, has four entries: a credit of the type deposit, a debit of the type withdrawal, a credit of the type interest posting and a debit of the type tax. The withdrawal is undone. Every entry then has `transactionDetails`, its `transactionId` is `S` and the id in the details, and the type in the details is the kind of the transaction with that id as the account lists it. Five entries were added, with higher ids: a credit of the type withdrawal, of 2,000.00, under the withdrawal's id; a debit of the type interest posting and a credit of the type tax; and a credit of the type interest posting and a debit of the type tax. Of the entries of each transaction, the one with the lowest id is a debit for a withdrawal and a tax, and a credit for a deposit and an interest posting. The credits less the debits are the account's balance. Read without the parameter, the same entries come, and none has `transactionDetails` (R68).

### R69 The external id of a transaction read by its id

- On an account: a deposit of 10,000.00 sent with no member `externalId`, a deposit of 100.00 and a withdrawal of 50.00, each with an external id, and `postInterest`. Each is read by the account's id and its own. The second deposit and the withdrawal have the `externalId` they were sent with. The first deposit and the interest posting have no member `externalId`. The second deposit is undone. Read again, it has `reversed` true and the same `externalId` (R69).

### R70 to R72 What Fineract refuses of an account

- **R70.** For an external id that no account has: a read of the account, a read of a transaction through it, a deposit and a withdrawal. Each is refused with the status, the error code and the entry of the rule.
- **R71.** An account on `CNZD` with a deposit of 100.00 under a `CHK-T-` id is closed on the business date, with `withdrawBalance` true. A deposit and a withdrawal are refused as the rule says, and the account's transactions are as they were. The account is read, with `status.closed` true and a balance of zero, and the deposit is read by its external id.
- **R72.** An account on `CNZD` with 100.00. `block`: a deposit and a withdrawal are refused. `unblock`: both are booked. The same on two more accounts for `blockDebit`, under which a withdrawal is refused and a deposit is booked, and for `blockCredit`, under which a deposit is refused and a withdrawal is booked. After each command the account read shows it in `subStatus`.

### R73 to R81 What a bank with dirty data does

- **R73.** A check customer gets an identifier of the type `IRD number` with a key `CHK-I-<h>`. A second of that type is refused. A second check customer is refused the same key and is given it with a hyphen added. A blank key and one of 51 characters are refused, and one of 50 is taken with another type. The list of each customer shows what it holds, and that of a third customer is empty. The same list by the customer's external id is a failure with the status `404`. Each refusal has the status and the error codes of the rule.
- **R74.** `KRNZ` is found or created. The check reads its rate, opens an account dated 2026-11-01 with 10,000.00, changes the rate to the other of 3.65 and 4.38, and opens a second such account. Each account shows the rate it was opened with. After `postInterest` each has the interest of 30 days at its own rate, 30.00 or 36.00. A change of the first account's rate is refused as the rule says.
- **R75 and R76.** A check customer and an account on `SUSD`, both dated 2025-03-11, with 1,000.00 on that day. A customer dated 2008-12-31 and an account dated 2025-03-01 for the check customer are refused as the rule says. After `postInterest` the account has 21 interest postings, dated the first day of each month from 2025-04-01 to 2026-12-01, and 21 of tax. Its `lastActiveTransactionDate` is 2025-03-11 before and after, and after a hold and its release. On an account on `CNZD` that was activated on 2026-11-01, it is that date, then 2026-11-10 after a deposit of that date, then 2026-11-12 after a withdrawal of that date. After an undo of the withdrawal it is 2026-11-10 again, and after an undo of the deposit 2026-11-01.
- **R77.** Three accounts with 10,000.00 from 2026-11-01, each with a hold of 100.00, are blocked, one by each command. On each: `postInterest` posts 30.00 and 5.25, `calculateInterest` is answered, the hold is released, a second hold is taken, and `close` is refused with both entries. An account that holds nothing is closed with `withdrawBalance` true and has no transaction more.
- **R78.** An account with 1,000.00 from 2026-11-01, 500.00 from 2026-11-10 and a withdrawal of 200.00 on 2026-11-12, and a hold of 300.00 dated the business date. A deposit dated 2026-11-20 and a withdrawal dated 2026-11-21 are booked, and the withdrawal and the second deposit are undone. The amount on hold is 300.00 throughout.
- **R79.** An account on `SNZD` with 5,000.00 from 2026-11-20 is closed with `withdrawBalance` true on the business date. It has no interest posting. `postInterest` is answered: the account is closed, has an interest posting of 5.50 and a tax of 0.96, both dated 2026-12-01, and a balance of 4.54: eleven days at 0.01% a day, and 17.5% of that. A withdrawal is refused as LG6 R71 says, and a second `postInterest` adds nothing.
- **R80.** An account is created and not approved: its `status.id` is 100, it has no `lastActiveTransactionDate`, it is in the list of accounts, a deposit is refused, and `postInterest` is answered and adds nothing.
- **R81.** On an account on `CNZD`, a deposit dated the business date and then one dated 2026-11-05. The check starts `ACC_RBAL` and waits for it (LG6 R43). For `2010-NZD` and for `1010-NZD`: the entry that the two reads of R37 give has `runningBalanceComputed` true and the figure of Fineract's report `Trial Balance Table` as its running balance. `orderBy=entryDate` is a failure with the status `500`.

### R84 What an extract needs of an account's interest

- **R84.** An account on `SNZD`, activated on 2026-11-01, with no money: `calculateInterest` is answered, the account has no transaction, `interestNotPosted` is zero and there is no `lastInterestCalculationDate`. An account on `CNZD` with 10,000.00 from 2026-11-01: the same, with one transaction before and after. An account on `SNZD` with 10,000.00 from 2026-11-01, after `postInterest`: its `lastInterestCalculationDate` is the business date, and after each of two `calculateInterest` the figure, the date and the number of its transactions are what they were. That account is then closed with `withdrawBalance` true on the business date: its figure is above zero, its date is the business date, and a `calculateInterest` is answered and leaves both.

### R87 A year of 366 days

- **R87.** An account on `SNZD`, dated 2024-02-01, with a deposit of 10,000.00 of that date. After `postInterest`: 34 interest postings, the first dated 2024-03-01 with 29.00, the second dated 2024-04-01 with 31.09, and the last dated 2026-12-01.

### R88 Interest on interest that was not rounded

- **R88.** An account on `SNZD`, dated 2026-10-01, with a deposit of 3,417.74 of that date. After `postInterest`: an interest posting dated 2026-11-01 with 10.59, and one dated 2026-12-01 with 10.29. Another with 15,104.84: 46.83 and 45.45.

### R46 to R65, R82, R83, R85 and R86

No automated test. R46 to R53, R82, R83, R85 and R86 were seen by hand, as their rules say. R54 to R65 are for review, of this item and of each later item that writes to Fineract or reads from it.

### R3, R7, R66

No automated test. R66 is for review.

R3 and R7, and what the checks cannot show of themselves, are shown by hand, once, and again by the closing demo of the roadmap:

1. `rebuild`, or `restore` from a backup of the baseline. `report` into a file outside the repository. `backup` to a folder outside the repository.
2. With `MYBANK_LEGACY_TEST_FINERACT` set and no second variable, the tests of `legacy/` are run as `legacy/README.md` says for a baseline. The live checks pass, and every behaviour check is skipped. `report` gives the file of step 1.
3. With both variables set, the behaviour checks are run alone. Each passes. The time is noted.
4. They are run a second time on the same Fineract. Each passes (R7).
5. `report` exits with `1` and says that Fineract is not quiet (R7).
6. `restore` from the folder of step 1. `report` gives the file of step 1.
7. The time of step 3 is written into `legacy/README.md`.

A Fineract whose business date is not in December 2026 is not built for this: R3's refusal is read in the code.

## Behaviour commits

LG6 adds tests and no production code, so no step has a red commit: a behaviour check of a true rule passes the first time it runs. In place of the red, each check is shown to assert. Before its commit it is run once with one expected figure or error code changed, and it must fail on that assertion. The change is not committed. Then the check is shown to be skipped without each variable, and to pass against a baseline. After every commit, `dotnet test` passes at the root and in `legacy/`, where every behaviour check is skipped.

A rule that a check shows to be wrong is corrected in the commit of that check, and the user is told (R8).

1. **The ground of the checks** (R1 to R6): the second variable and the two skips, the business date a check needs, a check customer and a check account dated in the past, and the two check products. LG1 R4 names the second variable in this commit.
2. **Errors, dates and amounts** (R9 to R14).
3. **Rounding and tax** (R15 to R18).
4. **Interest** (R19 to R23).
5. **External ids and the key** (R24 to R32).
6. **Changing history** (R33 to R39).
7. **Holds, the GL, customers and transfers** (R40 to R45).
8. **Wiring: how to work** (R7, R66). `legacy/README.md`, LG1 R33, and the seven steps shown by hand, with the time seen in step 3.
9. **Docs: what is verified** (R66). The amendments to the three ADRs and the other changes of the table below that are made when LG6 lands.

After LG closed, on 2026-12-22:

10. **What the review of 2026-12-21 left** (LG roadmap, section 7, row 19 (a)). The checks of R12, R21, R22, R32 and R40 assert what their rules say and they had left out, and R28 has its check of a key on a `GET`: the rule now says what that check saw. Each new assertion was shown to fail with its expected value changed, and the checks were run against a baseline.

11. **The journal of one account** (R67 and R68), for CH9 (CH9 R43). No red, as above: each check was shown to assert, and passed against a baseline. The check of R68 showed what a read of the baseline could not: that the entries an undo adds carry the type of their transaction.

12. **The external id of a transaction read by its id** (R69), for CH4 (CH4 R42). No red, as above: the check was shown to assert, and passed against a baseline. It saw what the two reads made for CH4 could not: a deposit that was sent with no external id, and an undone transaction.

On 2026-12-23:

13. **What Fineract refuses of an account** (R70 to R72), for CH10 (CH10 R8). No red, as above: each check was shown to assert, and passed against a baseline. Each code was as the files of the pinned image had suggested to CH10. The checks added the status and the error code at the top, which those files do not tell.

On 2026-12-30:

14. **What a bank with dirty data does** (R73 to R83), for MG6 (MG6 R38 and R39). No red, as above: each check was shown to assert, and passed against a baseline. The check of R76 showed the rule to be wrong as MG6 had it: an account with no deposit and no withdrawal shows the date on which it was activated, and not none.
15. **What an extract needs of an account's interest** (R84 to R86), for MG4 (MG4 R15). No red, as above: the check of R84 was shown to assert, and passed against a baseline, as MG4 had it.
16. **A year of 366 days** (R87), for MG8 (MG8 R30). No red, as above: the check was shown to assert, with 28.92 in the place of 29.00, and passed against a baseline.

On 2027-01-02:

17. **Interest on interest that was not rounded** (R88), for the margin of `AD6` (MG8 R26). No red, as above: the check was shown to assert, with 10.28 in the place of 10.29 and 45.46 in the place of 45.45, and passed against a baseline.

`Tooling.Tests` declares no new package.

LG6 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../roadmaps/lg-legacy-bank.md](../roadmaps/lg-legacy-bank.md) | Item LG6: what this spec found and decides. The closing demo: the checks are its last step. Principle 8: an observation that no check can make again is marked as seen by hand. Section 7, rows 2, 14 and 15. The tracking table, and section 9. |
| With this spec | [../glossary.md](../glossary.md) | The term "behaviour check", and the row of "Live check". |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| When this spec is accepted | [lg5-control-reports.md](lg5-control-reports.md) | "What these rules do not see": what R21 and R48 saw of `calculateInterest`, and what R33, R34, R39 and R43 saw of a reversed and of a back-dated transaction. R15 stands for a bank with nothing back-dated. No code changes. |
| When this spec is accepted | [lg2-reference-data.md](lg2-reference-data.md), [lg4-advancing-the-business-date.md](lg4-advancing-the-business-date.md) | "What these rules do not see": "in multiples of" is answered by R17, rounding by R15 and R16, and a year of 366 days is MG8's alone. No code changes. |
| Step 1 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | R4: the live checks of LG6 write, and run only with the second variable. |
| Step 8 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | R33: `legacy/README.md` says how to run the behaviour checks. |
| When LG6 lands | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | "What is left open": what was seen in the informal check is verified, by R11 and R12 and by the live checks of LG4, or seen by hand again (R46). |
| When LG6 lands | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | "What is left open": verified by R13, R14, R16 and R17. Corrected: interest at an exact half is rounded to even, not up (R15). Added: interest is worked out without the tax taken off (R18). |
| When LG6 lands | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), Amendments | "What is left open": verified by R10, R24, R25, R28, R30 and R33 to R35. Added: an undone transaction keeps its external id (R26); what a key belongs to (R29); the journal shows an undoing (R34); a running balance has the holds taken off (R40). Still seen by hand only: R51 and R52. |
| When LG6 lands | [../overview.md](../overview.md) | Section 4.5: what Fineract does with an undone and a back-dated transaction, as verified. |
| When LG6 lands | [../roadmaps/README.md](../roadmaps/README.md) | Section 4, the list under LG6: the answers, with their rules. |
| When LG6 lands | [../README.md](../README.md), [../roadmaps/lg-legacy-bank.md](../roadmaps/lg-legacy-bank.md) | "Current work", and the tracking table. |
