---
title: "LG2: Reference data"
status: accepted
language: en
created: 2026-12-19
updated: 2027-01-01
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/lg-legacy-bank.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/consumers/mywealth.md
  - docs/features/lg1-fineract-running-locally.md
  - docs/features/lg3-the-generator.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/lg5-control-reports.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/pe1-products.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
---

# LG2: Reference data

The second item of the [LG roadmap](../roadmaps/lg-legacy-bank.md). It stands on [LG1](lg1-fineract-running-locally.md): the Fineract that `start` brings up, the client and the command. It relies on [ADR 0001](../adr/0001-modules-and-hosts.md) points 47 and 48, on [ADR 0003](../adr/0003-clock-and-business-date.md) point 18 for the business date, and on [ADR 0004](../adr/0004-money-currency-and-rounding.md) points 3 to 5. It decides what ADR 0004 left to it under "What is left open": each deposit product of the legacy bank has the decimal places of its currency.

## Summary

LG2 gives the empty Fineract of LG1 its reference data: what Fineract must hold before the first customer or account is opened. It also gives the tooling the legacy bank's account number.

It adds:

- the reference data of the legacy bank, written once in `Tooling`: two currencies, sixteen GL accounts, withholding tax at one rate, four deposit products, and the settings of Fineract that the bank relies on;
- one more verb of the command, `load`, which puts the reference data into Fineract. Run on a Fineract that has it, `load` changes nothing;
- the account number: its form, its check digit, the bank and branch numbers of the legacy bank, and where Fineract holds it;
- live checks of the loaded reference data;
- a section of `legacy/README.md`.

It makes the choices the roadmap left to it (LG roadmap, section 7):

| Row | Choice | Rule |
|---|---|---|
| 9 | Cash accounting. Under accrual accounting Fineract 1.16.1 rounds each day's accrual to the cent, and what the rounding leaves out stays in the GL for good. | R9 |
| 10 | Decided in the roadmap, built here: the corporate products pay no interest and withhold no tax. | R7 |
| 11 | The account number is the external id of the account in Fineract. The legacy bank has the bank number `99` and one branch, `0001`. | R20 to R25 |
| 17 | The two savings products withhold tax at 17.5%. | R6 |

LG2 leaves these to later items:

- customers and accounts, and which base and suffix an account's number gets: LG3;
- the first business date, Fineract's scheduler and jobs, and what posts interest: LG4. LG2 switches the business date on and sets none. What LG2 saw of the posting of interest is under "What this spec takes from Fineract as seen", and LG4 builds on it;
- an `Idempotency-Key`, a second try after a conflict, and the reading of an amount: LG3, the first item that books something. `load` needs none of them (R17);
- transfers between accounts. Fineract refuses one until a GL account has been named for transfers, and LG2 names none (R10);
- fees, overdrafts, a minimum balance and dormancy: no product has any. If MG6 wants one of them for its dirty data, it changes these rules.

## Rules

The words of LG1 hold here: the tooling, an answer, a refusal, a failure, an error code. Words added below.

- **Reference data** is what R2 to R10 list.
- A **piece** of reference data is one thing Fineract holds for it: the selection of currencies, a GL account, a tax component, a tax group, a product, or a setting.
- A piece has a **key**, by which the tooling finds it in Fineract: the `glCode` of a GL account, the `name` of a tax component, of a tax group and of a setting, the `shortName` of a product.
- A piece is **as ruled** when Fineract holds it with every compared field as these rules give it (R18), **missing** when Fineract holds nothing under its key, and **different** otherwise.
- `<CUR>` stands for `NZD` or `USD`.
- **The load** is what the verb `load` does.

### What is loaded

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **One place.** The reference data is written once, as tables in the code of `Tooling`. The tables of R2 to R10 repeat it, and where the two differ the code is wrong. The load reads no file and no environment variable for it (LG1 R20). No id that Fineract gives a piece is written anywhere: on every run the tooling finds each piece by its key. | LG roadmap, principle 3 and section 7 row 3 | Tests; review |
| R2 | **Currencies.** Fineract keeps accounts in NZD and in USD: exactly these two are selected. The tooling has a table of its own with each currency's code and decimal places, NZD 2 and USD 2, the figures of ADR 0004 point 3. It shares no code with `Primitives`. | ADR 0004 points 3 and 4; ADR 0001 point 48 | Tests |
| R3 | **The chart of accounts** is the eight GL accounts of the table below, once for each currency: sixteen in all, and no other. A GL account's key is its `glCode`, a number and a currency. Each is of usage "detail", takes no manual entry, and is not disabled. | LG roadmap, item LG2 | Tests; live checks |
| R4 | **A GL account holds one currency.** Fineract's GL account has no currency: each journal entry carries one, and the account's balance in Fineract is one figure. An account that took entries in two currencies would have a balance that means nothing (ADR 0004 point 5). So each currency has GL accounts of its own, a product is mapped only to the accounts of its own currency (R9), and a tax component is credited to the account of its currency (R6). Fineract does not keep this rule. The mappings of R6 and R9 do, together with R3: no entry can be made by hand. | ADR 0004 point 5; LG roadmap, item LG5 | Tests |
| R5 | **The "Not used" accounts.** Fineract asks every product for a GL account for overdrafts, for transfers in suspense, for income from fees, from penalties and from interest on overdrafts, and for write-offs. The legacy bank does none of these. Each such mapping is given the "Not used" account of its type and currency, so the chart has no account that only looks as if it had a purpose. The balance of a "Not used" account is always zero. If it is not, Fineract has booked something the legacy bank does not do, and the control report shows it (LG5). | LG roadmap, item LG2: "and no more" | Tests; LG5 |
| R6 | **Withholding tax.** For each currency Fineract has one tax component, `Withholding tax 17.5% (<CUR>)`: 17.5%, credited to the liability account `2030-<CUR>`, from 2009-01-01. And one tax group, `Withholding tax (<CUR>)`, which holds that component alone, from the same date. The date is the opening date of Fineract's one office, and the first business date that LG4 chooses is not earlier. The two savings products withhold by the group of their currency (R7). This is the legacy bank's stand-in for RWT, and it differs from RWT on purpose: one rate for every customer, where RWT has a rate for each customer (PE4). The rate is one of RWT's own for a person, as [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R10 has them from Inland Revenue, and it is the rate of ADR 0004's example of a half: 0.60 of interest gives 0.105 of tax. | LG roadmap, section 7 row 17 | Tests; live checks |
| R7 | **The products** are the four of the table below, and no other. A product's key is its `shortName`. In Fineract a product has one currency, so "the product of the corporate customers' accounts" is two products. The two savings products pay interest and withhold tax. The two corporate products pay none and withhold none: their rate is 0 and they have no tax group. A first consumer then sees no interest entry and no tax entry on its accounts. The new core has the same four, by the same codes ([PE1](pe1-products.md) R25), and differs here since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) (R18 and R31): its two corporate products pay interest, `CNZD` 1.825% a year and `CUSD` 0.73%, and tax is withheld from it. In a migration each becomes the product of the new core with its code, and an account of `SNZD` that keeps an earlier rate goes under `SNZD-OLD` ([MG2](mg2-data-profiling-and-the-mapping-spec.md) R25 and R32). In a bank with dirty data the plan of one business date changes the rate of `SNZD` to 4.38 (MG6 R10). The table gives the rate that `load` gives it. | LG roadmap, item LG2 and section 7 row 10; [../consumers/mywealth.md](../consumers/mywealth.md), section 8 | Tests; live checks |
| R8 | **What every product has.** The number of decimal places of its currency, from the table of R2: Fineract takes it for each product and not from the currency, and accepts any number from 0 to 6. No "in multiples of". Interest worked out on the daily balance, with 365 days in a year, compounded monthly and posted monthly. No overdraft, no minimum balance, no lien, no lock-in, no charge, no fee on a withdrawal, and no tracking of dormancy. The new core differs in the last: since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) R23 the products `SNZD`, `SUSD` and `TNZD` of a local bank set a dormancy period. A migration makes no account dormant: it brings the date since which each is unused, and the first close of the new core does the rest ([MG2](mg2-data-profiling-and-the-mapping-spec.md) R29 and R32). R18 does not compare a lock-in: the load sends none, and one set by hand afterwards is not seen. | ADR 0004 point 3 and "What is left open" | Tests; live checks |
| R9 | **Cash accounting.** Every product has Fineract's accounting rule "cash based", with the mappings of the table below. Fineract's GL then holds a deposit, a withdrawal, an interest posting and the tax withheld from it, each as money, at the moment it is booked. Interest earned and not yet posted is not in the GL: it is a figure Fineract works out for each account, and the control report reads it from there (LG5). | LG roadmap, section 7 row 9 | Tests; live checks |
| R10 | **Settings.** The load switches one setting on: `enable-business-date`. It sets no business date: the first one is LG4's. The bank relies on seven more things that Fineract's image brings, in the table "What the load checks and does not change" below. The load changes none of them. It checks each, and a Fineract in which one differs is refused (R13): a hand has changed it, or the image is another one. One piece more is loaded since [MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) (R6): the value `IRD number` of Fineract's code `Customer Identifier`, the type of client identifier under which a customer's tax number is held. Its key is its name. Nothing else is loaded. Fineract keeps its one office and its payment types as the image brings them. No GL account is named for transfers between accounts, so Fineract refuses such a transfer. | LG roadmap, item LG2; ADR 0003 point 18 | Tests; live checks |

The chart of accounts (R3). The name of each account ends in its currency, as in `Customer deposits (NZD)`.

| `glCode` | Name | Type | What it holds |
|---|---|---|---|
| `1010-<CUR>` | `Settlement (<CUR>)` | Asset | The other side of every deposit and withdrawal: money on its way into or out of the bank. |
| `1900-<CUR>` | `Not used, asset (<CUR>)` | Asset | Nothing (R5). |
| `2010-<CUR>` | `Customer deposits (<CUR>)` | Liability | What the bank owes its customers: the sum of the accounts' balances. |
| `2030-<CUR>` | `Withholding tax payable (<CUR>)` | Liability | Tax withheld from interest and not yet paid over. Nothing pays it over, so it only grows. |
| `2900-<CUR>` | `Not used, liability (<CUR>)` | Liability | Nothing (R5). |
| `4900-<CUR>` | `Not used, income (<CUR>)` | Income | Nothing (R5). |
| `5010-<CUR>` | `Interest expense (<CUR>)` | Expense | Interest posted to accounts. |
| `5900-<CUR>` | `Not used, expense (<CUR>)` | Expense | Nothing (R5). |

The products (R7).

| `shortName` | Name | Currency | Interest a year | Tax group | For |
|---|---|---|---|---|---|
| `SNZD` | `Savings account (NZD)` | NZD | 3.65% | `Withholding tax (NZD)` | Ordinary customers |
| `SUSD` | `Savings account (USD)` | USD | 1.825% | `Withholding tax (USD)` | Ordinary customers |
| `CNZD` | `Corporate account (NZD)` | NZD | 0 | None | Corporate customers |
| `CUSD` | `Corporate account (USD)` | USD | 0 | None | Corporate customers |

The rates are chosen so that a figure can be checked by hand. With 365 days in a year, 3.65% is 0.01% a day and 1.825% is 0.005%: a day's interest is the balance divided by 10,000, or by 20,000. Which product a customer may have is not kept by Fineract. The generator keeps it (LG3).

The mappings of a product (R9).

| Fineract's mapping | GL account |
|---|---|
| `savingsReferenceAccountId` | `1010-<CUR>`, Settlement |
| `savingsControlAccountId` | `2010-<CUR>`, Customer deposits |
| `interestOnSavingsAccountId` | `5010-<CUR>`, Interest expense |
| `overdraftPortfolioControlId` | `1900-<CUR>`, Not used |
| `transfersInSuspenseAccountId` | `2900-<CUR>`, Not used |
| `incomeFromFeeAccountId`, `incomeFromPenaltyAccountId`, `incomeFromInterestId` | `4900-<CUR>`, Not used |
| `writeOffAccountId` | `5900-<CUR>`, Not used |

What the load checks and does not change (R10).

| What | As the image brings it | Why the bank relies on it |
|---|---|---|
| Setting `maker-checker` | Off | A write takes effect at once, with no second person to approve it. |
| Setting `rounding-mode` | On, with the value `6` | Half to even: how Fineract rounds an amount it is sent, and tax (see below). LG6 says what Fineract rounds and how ([LG6](lg6-verifying-fineracts-behaviour.md) R14 to R16). |
| Setting `savings-interest-posting-current-period-end` | Off | The interest of a month is dated the first day of the next month. |
| Setting `allow-backdated-transaction-before-interest-posting` | On | A transaction may be dated before an interest posting. LG6 and MG6 make such transactions. |
| Setting `enable-auto-generated-external-id` | Off | An account has an external id only when the caller gave it one (R24). |
| Working days | Every day of the week, and no holiday for the office | Every calendar day is a business date (ADR 0003). |
| Offices | One, with the id `1`, opened on 2009-01-01 | Every customer belongs to it, and the date of R6 is taken from it. |

### `load`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R11 | **The verb.** The command of LG1 R19 gets the verb `load`, with no argument: `dotnet run --project legacy/src/Tooling -- load`. Its exit codes and its two outputs are those of LG1 R19. It uses the client as LG1 R15 says. It does not start Fineract and makes no password: when Fineract cannot be reached, or the password store has no `api` password, it fails and says that `start` comes first. The load is one operation of the tooling, which the verb calls, so that the command of LG4 can call it too. | LG roadmap, item LG2 | Tests |
| R12 | **Reading comes first.** The load reads all it needs before it writes anything: `GET /configurations`, `/workingdays`, `/offices`, `/holidays?officeId=1`, `/currencies`, `/glaccounts`, `/taxes/component`, `/taxes/group` and `/savingsproducts`, and `GET /savingsproducts/{id}` for each product it found by its key; and last `GET /codes/name/Customer%20Identifier` and the same path with `/codevalues` (MG6 R6). From these it says of every piece whether it is as ruled, missing or different. | Principle 2 of the roadmap | Tests |
| R13 | **A different Fineract is refused.** When a piece is different, the load writes nothing and exits with `1`. It reports every difference, not only the first: the piece by its key, the field, what the rule gives and what Fineract holds. A key that Fineract holds twice is a difference. So is a checked setting of R10 that is not as the image brings it. The selection of currencies and `enable-business-date` are not refused when they differ: the load sets them (R14). The load never changes a GL account, a tax component, a tax group or a product that exists: the bank is rebuilt, not kept, and the way on is `remove`, `start` and `load`. A bank whose plan changed the rate of `SNZD` (MG6 R10) is refused for that difference, and rightly: `rebuild` loads before it opens. | LG roadmap, principle 2 | Tests |
| R14 | **Writing what is missing.** When nothing is different, the load writes in this order, and only where needed: it switches `enable-business-date` on, if it is off; it selects the two currencies, if the selection is not exactly these two; then it creates each missing GL account, in the order of R3's table, NZD first; each missing tax component; each missing tax group; each missing product, in the order of R7's table; and last the code value `IRD number`, by `POST /codes/{id}/codevalues` (MG6 R6). Each is one request. A piece that is as ruled is sent nothing. The id of a piece that another piece needs is taken from what was read, or from the answer that created it. | LG roadmap, item LG2 | Tests |
| R15 | **A load that stops.** A refusal or a failure in a request of R14 stops the load. It exits with `1` and says which piece it was writing and, for a refusal, Fineract's error codes. It does not try again (LG1 R18). What it has created stays. The next `load` finds those pieces as ruled and goes on with the rest. | LG roadmap, item LG3: safe to repeat | Tests |
| R16 | **A second load changes nothing.** On a Fineract in which every piece is as ruled, the load sends no request but those of R12, and writes that nothing was changed. | LG roadmap, item LG2 | Tests; by hand |
| R17 | **No `Idempotency-Key`.** The load looks before it creates, by key, so a request whose answer was lost is not sent again: the next run finds what it made. Fineract itself keeps `glCode`, and the name and short name of a product, unique. It does not keep the name of a GL account, of a tax component or of a tax group unique, so for those the look is the only guard. Two loads at the same time are not guarded against. | LG1, "LG1 leaves these to later items" | Tests |
| R18 | **What is compared.** For each kind of piece the fields of the table "The fields compared" below, and no other: what Fineract adds of its own (ids, labels, defaults the rules do not name) is not looked at. A number in Fineract's JSON is read as a decimal from its text, exactly, and never through binary floating point: `3.65` and `3.650000` are the same rate. A date in Fineract's JSON is an array of three numbers (`[2009,1,1]`), or, in what the tax routes answer, text (`"2009-01-01"`). The load reads both. What it sends is a JSON number written from a decimal in the invariant culture, and a date as `yyyy-MM-dd` text with `dateFormat` and `locale` beside it. | LG1 R18; ADR 0004 point 38, as a habit and not as a rule that binds `legacy/` | Tests |
| R19 | **Output, time and chance.** The load writes one line for each piece it created or set, which names the piece by its key. It writes no password (LG1 R14). It reads no clock but for the client's time limit, and draws no random number. The one date it sends is the date of R6. So the same Fineract image always gets the same reference data (principle 3). | LG roadmap, principle 3; LG1 R21 | Tests; review |

The fields compared (R18). A field of Fineract's answer is named as Fineract names it.

| Piece | As ruled when |
|---|---|
| The selection of currencies | The codes in `selectedCurrencyOptions` are NZD and USD, in any order, and no other. |
| A setting | `enabled` is as R10 gives it. For `rounding-mode`, `value` too. |
| Working days, holidays, offices | `recurrence` is `FREQ=WEEKLY;INTERVAL=1;BYDAY=MO,TU,WE,TH,FR,SA,SU`. The list of holidays is empty. There is one office, with `id` 1 and `openingDate` 2009-01-01. |
| A GL account | `name`, `type.id` (1 asset, 2 liability, 4 income, 5 expense), `usage.id` 1, `manualEntriesAllowed` false, `disabled` false. |
| A tax component | `percentage` 17.5, `creditAccount.id` is the id of `2030-<CUR>`, `startDate` 2009-01-01. Not `creditAccountType`: Fineract was seen to answer "equity" there whatever it was sent. |
| A tax group | `taxAssociations` has one entry, whose `taxComponent.id` is the id of the component of R6 and whose `startDate` is 2009-01-01. |
| A product | `name`; `currency.code`; `currency.decimalPlaces`; no `currency.inMultiplesOf`; `nominalAnnualInterestRate`; `interestCompoundingPeriodType.id` 4; `interestPostingPeriodType.id` 4; `interestCalculationType.id` 1; `interestCalculationDaysInYearType.id` 365; `accountingRule.id` 2; `withHoldTax`, and `taxGroup.id` when it is true; `allowOverdraft`, `enforceMinRequiredBalance`, `lienAllowed`, `withdrawalFeeForTransfers` and `isDormancyTrackingActive` all false; `charges` empty; and in `accountingMappings` the nine accounts of R9, each by its `glCode`. |
| The code value `IRD number` | `active` is true (MG6 R6). |

### The account number

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R20 | **Its form.** An account number of the legacy bank is sixteen digits in four parts: the bank number (two digits), the branch number (four), the base (seven) and the suffix (three). As text it is always `BB-bbbb-AAAAAAA-SSS`: nineteen characters, with a hyphen after the second, the sixth and the thirteenth digit. The tooling reads no other spelling: no spaces, no missing hyphen, no part with fewer digits. The type is `AccountNumber`, in `Tooling`. It is the tooling's own code and shares none with the bank (ADR 0001 point 48). | Glossary, "Account number"; LG roadmap, item LG2 | Tests |
| R21 | **Its check.** Each of the sixteen digits is multiplied by its weight, and the products are added up. The weights, in the order of the digits: `0 0` for the bank number, `6 3 7 9` for the branch number, `0 10 5 8 4 2 1` for the base, `0 0 0` for the suffix. The number passes when the sum divides by 11. These are the weights New Zealand banks commonly use for a base below `0990000`. A base from `0990000` up has other weights at a real bank. The legacy bank issues none, and the tooling refuses one. | LG roadmap, section 7 row 11 | Tests |
| R22 | **Bank and branch.** The legacy bank has the bank number `99` and one branch, `0001`, which stands for Fineract's one office. An `AccountNumber` can be made only with this bank number and this branch number: any other is not an account of the legacy bank, and is refused. Neither number is held anywhere in Fineract but inside the account numbers. A second branch is added by a change to this rule. The new core has the same two numbers, in code of its own ([CL2](cl2-customers-and-accounts.md) R10), because a migrated account keeps its account number. | LG roadmap, section 7 row 11 | Tests; review for "not a real bank" (see below) |
| R23 | **Making one.** Given a serial from `000000` to `098999` and a suffix from `000` to `999`, the tooling makes the account number whose base is the six digits of the serial followed by the one digit that lets the number pass R21. For one serial in eleven that digit would have to be ten: there is then no account number, the tooling says so, and the caller takes the next serial. The suffix does not change the digit. Which serial and which suffix an account gets is the generator's (LG3). | LG roadmap, item LG2 | Tests |
| R24 | **Where Fineract holds it.** The account number is the external id (`externalId`) of the savings account, in the text of R20. LG3 gives it when it opens the account. Fineract keeps an external id unique among all savings accounts, and finds an account by it: `GET /savingsaccounts/external-id/{externalId}`. This is the number that is the same in every rebuild (LG roadmap, section 7 row 3). | LG roadmap, section 7 rows 3 and 11 | Live checks; LG3 |
| R25 | **Fineract's own account number** (`accountNo`) is left to Fineract, which makes it from the account's id. It is not the same in two builds of the same bank, and nothing outside Fineract uses it: not the generator's plan, not a control report's key, not the Fineract adapter. | LG roadmap, section 7 row 3 | Review |

Account numbers by R21 to R23, for the tests: the serials `000000` to `000006` with the suffix `000` give `99-0001-0000002-000`, `99-0001-0000010-000`, `99-0001-0000029-000`, `99-0001-0000037-000`, `99-0001-0000045-000`, `99-0001-0000053-000` and `99-0001-0000061-000`. The serial `000007` gives none, and neither does `098999`. The serial `000008` gives `99-0001-0000088-000`. Of the 99,000 serials, 90,000 give a number.

Why the external id and not Fineract's own account number. Fineract takes an `accountNo` of the caller's choosing, of at most 20 characters, when an account is opened. Three things were seen that speak against it. The answer to such a request does not carry the account's id, where the answer to a request without `accountNo` does. The list of accounts takes a filter `externalId` that works, and a filter `accountNo` that it ignores: it answered with every account. And only the external id has a route of its own.

### Live checks and documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R26 | **Live checks.** The live checks of LG2 are run after `load`, as LG1 R4 says, and write nothing. They show that the real Fineract holds the reference data, and that the real Fineract answers in the shapes the canned responses have. | LG roadmap, principle 7; LG1 R4 | Live checks |
| R27 | **Documents.** `legacy/README.md` says: what `load` does, that it comes after `start`, and what to do when it refuses a Fineract; the four products by short name; the chart of accounts in one line, and why each currency has its own; the bank and branch numbers, and that an account is found by its external id. LG1 R19 and LG1 R33 name `load` among the verbs. | LG roadmap, item LG2 | Review |

What this spec takes from Fineract as seen. Everything below was seen on 2026-12-19, on the pinned image, through its API, on a Fineract started for the purpose and thrown away. On a second, empty one the load was then carried out by hand, in the order of R14 and with the bodies under "Routes and wire shapes": it made 26 changes, and a second pass found nothing to change. Each observation that a rule relies on and that needs an account to be shown is named here for LG6 to verify (LG roadmap, section 8).

- **Why not accrual accounting** (R9). Fineract has a job, "Add Accrual Transactions For Savings", for products with the accounting rule "accrual periodic". It books each day's interest as a transaction of its own, debit interest expense and credit interest payable, rounded to the product's decimal places on that day. An account with 1,234.56 at 3.65% earns 0.123456 a day. Fineract booked 0.12 on each of five days, and then, on a balance of 1,000.00, 0.10 on each of seven: 1.30 in all. The interest posted for those twelve days was 1.32, and the posting took 1.32 out of interest payable. The 0.02 stayed in the GL, and nothing later cleared it. It follows that on a small balance, where each day rounds to nothing and the month does not, the difference adds up month after month, and that interest expense is not what was paid. Under cash accounting the same posting is one entry, debit interest expense and credit customer deposits, for the amount posted.
- **What a product books under cash accounting** (R9). A deposit: debit Settlement, credit Customer deposits. An interest posting: debit Interest expense, credit Customer deposits. The tax withheld from it: debit Customer deposits, credit Withholding tax payable. Each journal entry carried the currency of its product. A product with the rate 0 was posted nothing, not an amount of zero. A withdrawal was seen only under accrual accounting, where it was the reverse of a deposit; LG3 sees it under cash accounting.
- **What posts interest.** Fineract's job "Post Interest For Savings" does not do it for a product with cash accounting. For each such account its journal entry named no GL account, the database refused the entry, the account was left without its interest, and the job still ended as a success. For a product with accrual accounting, or with none, the same job posted the interest and withheld no tax, though the product had a tax group. The command `postInterest` on one account (`POST /savingsaccounts/{id}?command=postInterest`) did all of it under cash accounting: it posted the interest of each month that had ended, dated the first day of the next month, withheld the tax and booked both as above. A second `postInterest` changed nothing. So under R9 the job cannot be what posts interest. LG4 decides what does; the command is what was seen to work.
- **How tax is rounded** (R6, R10). To the product's decimal places, a half going to the even digit: interest of 0.20 gave tax of 0.04 (0.035), 0.60 gave 0.10 (0.105), 1.00 gave 0.18 (0.175), and 12.00 gave 2.10. ADR 0004 point 23 would give 0.11 for the second. The tax transaction and the interest transaction were not always made in the same order.
- **What Fineract does not enforce** (R4, R8, R17). It created a product in a currency that was not selected, and a product in NZD with three decimal places. It created two GL accounts of one name, two tax components of one name and two tax groups of one name. It refused a second `glCode` and a second product name or short name, each with the status `403` and an error code of its own. It refused to drop a selected currency that a product uses.
- **Tax dates.** A tax component created without a start date got the business date of that moment as its start date. So the load always sends the date of R6.
- **The business date switched on and not set.** `GET /businessdate` answers an empty list. In that state Fineract created everything the load creates, and a customer too. Nothing is meant to be booked in that state: LG4 sets the first business date before anything else.
- **Transfers** (R10). A transfer between two savings accounts was refused, with the status `404` and the error code `error.msg.financialActivityAccount.not.found` in its `errors`. Fineract wants one GL account for all such transfers, whatever their currency, which R4 would not allow as it stands. The item that first needs a transfer changes these rules.
- **The account number** (R24, R25). As written under the rules above. A second account with an external id already in use was refused, with the status `403` and the error code `error.msg.savingsaccount.unknown.data.integrity.issue`.

What these rules do not see:

- **Whether `99` is free.** No bank is known to use it: it is not in the table of bank numbers that Inland Revenue gives with the check algorithm, as a public library of check digits repeats it, and not in a public list of the banks' numbers. Payments NZ's own register, which is the authority, was not read. The weights of R21 are from the same library and were not read in the authority's own document. The library's example of a valid number, `01-0242-0100194-00`, passes R21.
- **A piece beyond these.** A seventeenth GL account, a fifth product, a third tax group: the load does not look for them. Only the selection of currencies is checked for "no other". Once anything but the tooling has written to Fineract it is not the baseline (principle 2).
- **A product in use.** R13 refuses a product that differs, and cannot say whether accounts were opened under it while it differed. In a bank with dirty data they were: an account keeps the rate with which it was opened (LG6 R74), and the accounts opened before and after the change earn at two rates.
- **Interest earned and not yet posted** is not in Fineract's GL (R9). The two trial balances of a migration cannot be compared on it. MG compares accrued interest for each account, as its own layer of the migration reconciliation.
- **How interest and tax are rounded.** Answered by LG6: both are rounded half to even, a tax that rounds to zero is not booked, and the two halves of tax above that go up, 0.035 and 0.175, are made again by a behaviour check ([LG6](lg6-verifying-fineracts-behaviour.md) R15 and R16).
- **A year of 366 days.** "365 days in a year" was not tried across a 29 February when this spec was built. It has been since: every day is one of 365, the 29th of February among them ([LG6](lg6-verifying-fineracts-behaviour.md) R87).
- **"In multiples of".** R8 leaves it unset. Set to 5 on a product made for the purpose, it changed nothing in a deposit, in interest or in tax ([LG6](lg6-verifying-fineracts-behaviour.md) R17).
- **Who may have which product**, and that a corporate customer has one account in each currency: LG3.
- **Two loads at once** (R17).

## Domain types

All in `Tooling`, and all the tooling's own.

| Type | What it is | What it keeps |
|---|---|---|
| The currency table | NZD and USD, each with its decimal places (R2). | A code that is not in the table gives no currency. |
| `AccountNumber` | An account number of the legacy bank (R20 to R23): bank number, branch number, base and suffix. | It exists only if it has the form of R20, passes R21, has the bank number and a branch number of R22, and a base below `0990000`. Its text is the form of R20, and reading that text gives the same number back. Two with the same digits are equal. |
| The reference data | The tables of R2 to R10, as data (R1). | Every product has the decimal places of its currency. Every GL account a product or a tax component names is in the chart and has that product's or component's currency. Every key is used once. A short name has at most four characters, which is Fineract's limit. |
| The state of a piece | As ruled, missing, or different (R12), and for a different piece each field with what the rule gives and what Fineract holds. | A piece has exactly one state. |

## Routes and wire shapes

These are Fineract's routes and shapes, not the bank's. They are what Fineract 1.16.1 sent on 2026-12-19, and the canned responses of `Tooling.Tests` are made from them. Paths are below the base address of LG1 R9. An error body has the shape LG1 gives.

What the load reads (R12):

| Request | Body of the answer, as far as the load reads it |
|---|---|
| `GET /configurations` | `{"globalConfiguration":[{"id":44,"name":"enable-business-date","enabled":false,"value":0,"trapDoor":false}, …]}`. A setting with a text value has `stringValue` too. |
| `GET /workingdays` | `{"id":1,"recurrence":"FREQ=WEEKLY;INTERVAL=1;BYDAY=MO,TU,WE,TH,FR,SA,SU", …}` |
| `GET /offices` | `[{"id":1,"name":"Head Office","externalId":"1","openingDate":[2009,1,1],"hierarchy":"."}]` |
| `GET /holidays?officeId=1` | `[]` |
| `GET /currencies` | `{"selectedCurrencyOptions":[{"code":"USD","name":"US Dollar","decimalPlaces":2, …}],"currencyOptions":[ … ]}`. The image selects USD alone. |
| `GET /glaccounts` | An array. On the image it is empty. An entry is shown below. |
| `GET /taxes/component` | An array, empty on the image. An entry is shown below. |
| `GET /taxes/group` | An array, empty on the image. An entry has `id`, `name` and `taxAssociations`, each with a `taxComponent` (as below) and a `startDate` as text. |
| `GET /savingsproducts` | An array, empty on the image. An entry has `id`, `name` and `shortName`, and neither `accountingMappings` nor `taxGroup`. |
| `GET /savingsproducts/{id}` | One product, shown below. |

What the load writes (R14). Every answer has the status `200`.

| Request | Body sent | Body of the answer |
|---|---|---|
| `PUT /configurations/name/enable-business-date` | `{"enabled":true}` | `{"resourceId":44,"changes":{"enabled":true}}` |
| `PUT /currencies` | `{"currencies":["NZD","USD"]}` | `{"currencies":["NZD","USD"],"changes":{"currencies":["NZD","USD"]}}` |
| `POST /glaccounts` | `{"glCode":"2010-NZD","name":"Customer deposits (NZD)","type":2,"usage":1,"manualEntriesAllowed":false}` | `{"resourceId":3}` |
| `POST /taxes/component` | `{"name":"Withholding tax 17.5% (NZD)","percentage":17.5,"creditAccountType":2,"creditAccountId":4,"startDate":"2009-01-01","dateFormat":"yyyy-MM-dd","locale":"en"}` | `{"resourceId":1}` |
| `POST /taxes/group` | `{"name":"Withholding tax (NZD)","taxComponents":[{"taxComponentId":1,"startDate":"2009-01-01"}],"dateFormat":"yyyy-MM-dd","locale":"en"}` | `{"resourceId":1}` |
| `POST /savingsproducts` | Shown below. | `{"resourceId":1}` |

The body that creates `SNZD`. A corporate product has the rate `0` and neither `withHoldTax` nor `taxGroupId`.

```json
{
  "name": "Savings account (NZD)",
  "shortName": "SNZD",
  "currencyCode": "NZD",
  "digitsAfterDecimal": 2,
  "nominalAnnualInterestRate": 3.65,
  "interestCompoundingPeriodType": 4,
  "interestPostingPeriodType": 4,
  "interestCalculationType": 1,
  "interestCalculationDaysInYearType": 365,
  "accountingRule": 2,
  "savingsReferenceAccountId": 1,
  "savingsControlAccountId": 3,
  "interestOnSavingsAccountId": 7,
  "overdraftPortfolioControlId": 2,
  "transfersInSuspenseAccountId": 5,
  "incomeFromFeeAccountId": 6,
  "incomeFromPenaltyAccountId": 6,
  "incomeFromInterestId": 6,
  "writeOffAccountId": 8,
  "withHoldTax": true,
  "taxGroupId": 1,
  "locale": "en"
}
```

A GL account, as `GET /glaccounts` lists it:

```json
{
  "id": 3, "name": "Customer deposits (NZD)", "glCode": "2010-NZD",
  "disabled": false, "manualEntriesAllowed": false,
  "type": { "id": 2, "code": "accountType.liability", "value": "LIABILITY" },
  "usage": { "id": 1, "code": "accountUsage.detail", "value": "DETAIL" },
  "nameDecorated": "Customer deposits (NZD)", "tagId": { "id": 0 }
}
```

A tax component, as `GET /taxes/component` lists it. Its date is text, and `creditAccountType` is not what was sent:

```json
{
  "id": 1, "name": "Withholding tax 17.5% (NZD)", "percentage": 17.5,
  "creditAccountType": { "id": 3, "code": "accountType.equity", "value": "accountType.equity" },
  "creditAccount": { "id": 4, "name": "Withholding tax payable (NZD)", "glCode": "2030-NZD" },
  "startDate": "2009-01-01"
}
```

A product, as `GET /savingsproducts/{id}` gives it, with the fields R18 compares. A product without a tax group has no `taxGroup`, and a rate of zero is written `0.0`:

```json
{
  "id": 1, "name": "Savings account (NZD)", "shortName": "SNZD",
  "currency": { "code": "NZD", "name": "New Zealand Dollar", "decimalPlaces": 2 },
  "nominalAnnualInterestRate": 3.65,
  "interestCompoundingPeriodType": { "id": 4, "value": "Monthly" },
  "interestPostingPeriodType": { "id": 4, "value": "Monthly" },
  "interestCalculationType": { "id": 1, "value": "Daily Balance" },
  "interestCalculationDaysInYearType": { "id": 365, "value": "365 Days" },
  "withdrawalFeeForTransfers": false, "allowOverdraft": false, "enforceMinRequiredBalance": false,
  "lienAllowed": false, "isDormancyTrackingActive": false,
  "withHoldTax": true, "taxGroup": { "id": 1, "name": "Withholding tax (NZD)" },
  "accountingRule": { "id": 2, "code": "accountingRuleType.cash", "value": "CASH BASED" },
  "accountingMappings": {
    "savingsReferenceAccount": { "id": 1, "name": "Settlement (NZD)", "glCode": "1010-NZD" },
    "savingsControlAccount": { "id": 3, "name": "Customer deposits (NZD)", "glCode": "2010-NZD" },
    "interestOnSavingsAccount": { "id": 7, "name": "Interest expense (NZD)", "glCode": "5010-NZD" },
    "overdraftPortfolioControl": { "id": 2, "name": "Not used, asset (NZD)", "glCode": "1900-NZD" },
    "transfersInSuspenseAccount": { "id": 5, "name": "Not used, liability (NZD)", "glCode": "2900-NZD" },
    "incomeFromFeeAccount": { "id": 6, "name": "Not used, income (NZD)", "glCode": "4900-NZD" },
    "incomeFromPenaltyAccount": { "id": 6, "name": "Not used, income (NZD)", "glCode": "4900-NZD" },
    "incomeFromInterest": { "id": 6, "name": "Not used, income (NZD)", "glCode": "4900-NZD" },
    "writeOffAccount": { "id": 8, "name": "Not used, expense (NZD)", "glCode": "5900-NZD" }
  },
  "charges": []
}
```

Refusals the tests use:

| Request | Status | Error code |
|---|---|---|
| `POST /glaccounts` with a `glCode` in use | `403` | `error.msg.glAccount.unknown.data.integrity.issue` |
| `POST /savingsproducts` with a name or a short name in use | `403` | `error.msg.savingsproduct.unknown.data.integrity.issue` |
| `POST /savingsproducts` without a mapping | `400` | `validation.msg.validation.errors.exist`, with one entry for each mapping, such as `validation.msg.savingsproduct.savingsControlAccountId.cannot.be.blank` |
| `PUT /currencies` that drops a currency a product uses | `403` | `validation.msg.domain.rule.violation` |
| `GET /savingsaccounts/external-id/{externalId}` for an external id no account has | `404` | `error.msg.resource.not.found` |

## Test list

All tests are in `Tooling.Tests`, and are written as LG1's are: a handler in place of the network that answers with canned responses and records every request, and no real Docker. A test of the load starts from one of two sets of canned responses: **the image**, which is what an empty Fineract answers to the reads of R12, and **the loaded bank**, which is what it answers when every piece is as ruled. A test changes one answer of a set to make its case.

### R20 to R22 The account number

- Each of the eight numbers under the rules is read from its text, gives the same text back, and has the four parts it should.
- `99-0001-0000003-000` does not pass the check. For every number of the eight, each change of one digit of the branch number or of the last six digits of the base gives a number that does not pass.
- Text that is not in the form: no hyphens, a space for a hyphen, a hyphen in another place, a suffix of two digits, a base of eight, a letter, nothing at all. Each is refused, and the reason says that the form is wrong.
- `01-0242-0100194-000` passes the check and is refused: it is not an account of the legacy bank. So is a number with the bank number `99` and the branch `0002` whose digits pass the check.
- A number with the bank number `99`, the branch `0001` and a base of `0990000` or more is refused, whatever its digits add up to.
- Two numbers read from the same text are equal, and two that differ in the suffix alone are not.

### R23 Making an account number

- The serials `000000` to `000006` and `000008`, with the suffix `000`, give the eight numbers under the rules.
- The serials `000007` and `098999` give no number.
- A suffix of `001` or `999` gives the same base as `000`.
- Every serial from `000000` to `098999`: the number made, when there is one, passes the check, and reading its text gives it back. 90,000 serials give a number and 9,000 give none.
- A serial above `098999`, a serial below zero and a suffix above `999` are refused.

### R1 to R10 The reference data

- There are two currencies, NZD and USD, each with two decimal places.
- There are sixteen GL accounts, eight for each currency, with the codes, names and types of R3's table. No `glCode` is used twice, and no name.
- Every product has the decimal places that the currency table gives its currency. The test reads the table: it does not hold the figure 2.
- There are four products, with the short names, names, currencies and rates of R7's table. No short name has more than four characters.
- Each of the nine mappings of each product names a GL account of the chart, of the product's currency and of the type Fineract asks for that mapping. A mapping the bank does not use names a "Not used" account, and no other mapping does.
- Each savings product names the tax group of its currency. Each corporate product names none and has the rate 0.
- Each tax component is credited to the withholding tax account of its currency, and each tax group holds the component of its currency alone.
- `enable-business-date` is the only setting the load sets, and the seven things of R10's table "What the load checks and does not change" are the ones it checks.

### R12, R18 Reading what Fineract holds

- From the image: the selection of currencies is different, `enable-business-date` is off, every checked setting is as the image brings it, and all sixteen GL accounts, both tax components, both tax groups and all four products are missing.
- From the loaded bank: every piece is as ruled.
- From the loaded bank with one answer changed, each line is one case, and exactly the piece named is different, with the field named: a GL account with another name; of another type; that takes manual entries; that is disabled. A tax component with 15 percent; credited to another GL account; from another date. A tax group with two components; with its component from another date. A product with three decimal places; in the other currency; with `inMultiplesOf` 5; with another rate; compounded daily; posted quarterly; on the average daily balance; with 360 days; with the accounting rule 3; with one mapping moved to another GL account; without its tax group; with a tax group where it should have none; with an overdraft; with a charge.
- A rate written `3.650000` is as ruled, and so is a percentage written `17.50`. A rate written `3.6500001` is different.
- A tax component whose `creditAccountType` is "equity" is as ruled.
- A start date given as `[2009,1,1]` and one given as `"2009-01-01"` are both as ruled.
- Two tax components of the same name: different, found twice. The same for two GL accounts with one `glCode` in the list, and two tax groups of one name.
- Each checked setting of R10 in turn, not as the image brings it: `maker-checker` on; `rounding-mode` with the value 4; `savings-interest-posting-current-period-end` on; `allow-backdated-transaction-before-interest-posting` off; `enable-auto-generated-external-id` on; working days without Sunday; one holiday; a second office; the office opened on another date. Each is different. A setting whose name Fineract does not list is different too.
- A selection of NZD, USD and EUR is different. A selection of USD and NZD, in that order, is as ruled.
- A piece the rules do not have (a seventeenth GL account, a fifth product) changes nothing in the result.

### R11, R14, R19 Loading an empty Fineract

- From the image, the handler saw, after the reads and in this order, with the `POST` of the code value `IRD number` as the last (MG6 R6): the `PUT` that switches the business date on; the `PUT` of the two currencies; sixteen `POST /glaccounts`, in the order of R3's table, NZD first; two `POST /taxes/component`; two `POST /taxes/group`; four `POST /savingsproducts`, in the order of R7's table. 26 writes, and no other request that is not a `GET`.
- Each body sent is the one under "Routes and wire shapes" for its piece, with the ids the canned answers gave: the tax component names the id that the answer to `POST /glaccounts` gave for `2030-<CUR>`, the tax group names the id of its component, and each product names the ids of its nine GL accounts and, for a savings product, of its tax group.
- No request sets a business date, and none goes to a route of R12's list with another method than those above.
- The command exits with `0` and wrote 27 lines, each naming its piece by its key.
- With no verb and with `load extra`, the command exits with `2`, as LG1 R19 says, and the usage it writes names `load`.
- When the handler fails to connect, `load` exits with `1` and names `start`. When the password store has no `api` password, the same, and no store was made or changed.
- When Fineract answers `401`, `load` exits with `1`.
- Nothing the command wrote, in any test of the load, holds the password the client was given.

### R13 A different Fineract

- From the loaded bank with the name of one GL account changed: the command exits with `1`, names the `glCode`, the field `name`, the name the rule gives and the name Fineract holds, and the handler was sent no request that is not a `GET`.
- From the image with `maker-checker` on: the same, and nothing was written, though almost every piece is missing.
- Two differences, a product's rate and a tax component's percentage, are both reported.
- From the loaded bank with one GL account missing and one product different: nothing is written, the missing account included.

### R15 to R17 A load that stops, and a second load

- **A second load.** From the loaded bank: the handler was sent the requests of R12 and no other, the command wrote that nothing was changed, and exits with `0`.
- **Partly loaded.** The business date on, both currencies selected, the first ten GL accounts there and nothing else: the handler saw six `POST /glaccounts`, then the tax components, the tax groups and the products, and no `PUT`. The tax component for NZD names the id that was read for `2030-NZD`, not one from an answer.
- **A refusal.** The `POST` of the fifth GL account is refused with `error.msg.glAccount.unknown.data.integrity.issue`: the command exits with `1`, names `2900-NZD` and the error code, and sent no request after it.
- **A failure.** The `POST` of the first tax group gets no response: the command exits with `1`, names the tax group, and sent no request after it. The handler saw each request once.
- **A lost answer.** A run in which the `POST` of the first tax component failed is followed by a run from canned responses in which that component is there: the second run sent no `POST /taxes/component` for NZD, and one for USD.
- No request of any test of the load carries an `Idempotency-Key`.

### R26 Live checks

They run when `MYBANK_LEGACY_TEST_FINERACT` is set, against a Fineract that `start` brought up and `load` has loaded. Each uses the real client. None writes.

- The reads of R12, made by the code of the load, find every piece as ruled.
- `GET /savingsproducts/{id}` for each of the four products: `currency.decimalPlaces` is 2 and `accountingRule.id` is 2.
- `GET /configurations/name/enable-business-date` answers `enabled` true.
- `GET /savingsaccounts/external-id/99-0001-0000003-000` is a refusal with the status `404` and the error code `error.msg.resource.not.found`. The number does not pass the check, so no account can have it.
- Without the variable each is reported as skipped, with a reason that names the variable.

### R24, R25, R27

No automated test. R24 and R25 bind LG3, whose tests open accounts. R27 is for review.

What the tests above cannot show of the load is shown by hand, once, on a Fineract that `start` has just built, and again by the closing demo of the roadmap:

1. `load` exits with `0` and writes 27 lines (26 until MG6 R6).
2. A second `load` writes that nothing was changed.
3. With `MYBANK_LEGACY_TEST_FINERACT` set, the live checks of LG1 and LG2 run and pass.
4. The name of one GL account is changed by hand, through Fineract's API. `load` exits with `1`, names the account and both names, and changes nothing. `remove`, `start` and `load` give a bank that the live checks pass again.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. After every commit but a red one, `dotnet test` passes at the root and in `legacy/`.

1. **The account number: form, check, bank and branch** (R20 to R22). Red, then green.
2. **Making an account number** (R23). Red, then green.
3. **The reference data** (R1 to R10): the currency table and the tables of pieces, with the tests of what they keep. Red, then green.
4. **Reading what Fineract holds** (R12, R18). The two sets of canned responses come in here. Red, then green.
5. **Loading an empty Fineract** (R11, R14, R19). The verb comes in here, and LG1 R19 names it in the same commit. Red, then green.
6. **A different Fineract** (R13). Red, then green.
7. **A load that stops, and a second load** (R15 to R17). Red, then green.
8. **The live checks** (R26). Tests and no production code: written, shown to be skipped without the variable, and passed once against a Fineract that `load` has loaded.
9. **Wiring: how to work** (R27). `legacy/README.md`, LG1 R33, and the four steps shown by hand.

`Tooling` still declares no package: the JSON reader of the base class library reads a number as a decimal.

LG2 changes these documents. An `accepted` ADR is changed by an amendment (LG roadmap, principle 9), and an `accepted` spec in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../roadmaps/lg-legacy-bank.md](../roadmaps/lg-legacy-bank.md) | Section 7, rows 9, 11 and 17, which this spec decides. Items LG4 and LG6, which take up what LG2 saw of the posting of interest, of tax and of accrual accounting. The tracking table. |
| With this spec | [../glossary.md](../glossary.md) | The term "reference data". The row of RWT says what the legacy bank's withholding tax is not. |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| Step 5 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | R19: the verb `load`. |
| Step 9 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | R33: `legacy/README.md` describes six verbs. |
| When LG2 lands | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | "What is left open": each deposit product of the legacy bank has the decimal places of its currency, by R8, and Fineract itself would have accepted any other number. Withholding tax was seen to be rounded half to even. |
| When LG2 lands | [../README.md](../README.md), [../roadmaps/lg-legacy-bank.md](../roadmaps/lg-legacy-bank.md) | "Current work", and the tracking table. |
