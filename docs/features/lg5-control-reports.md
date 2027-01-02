---
title: "LG5: Control reports"
status: accepted
language: en
created: 2026-12-20
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/lg-legacy-bank.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/features/lg1-fineract-running-locally.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg3-the-generator.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/features/mg4-the-extract.md
  - docs/features/mg9-transform-and-package.md
---

# LG5: Control reports

The fifth item of the [LG roadmap](../roadmaps/lg-legacy-bank.md). It stands on [LG1](lg1-fineract-running-locally.md), for the client and the command; on [LG2](lg2-reference-data.md), for the currency table, the chart of accounts and cash accounting; and on [LG4](lg4-advancing-the-business-date.md), for what a closed business date is and for the job `ACC_RBAL`. It relies on [ADR 0001](../adr/0001-modules-and-hosts.md) points 47 and 48, and follows [ADR 0004](../adr/0004-money-currency-and-rounding.md) point 5 as a habit: a figure that covers several currencies is given once for each.

## Summary

LG5 lets the legacy bank be counted from its own books. One verb reads Fineract and writes the control report: what Fineract holds as at the business date it last closed, as counts, sums and a trial balance, with the report's own checks that these agree with each other.

It adds:

- **the control report**: one text in a fixed form, made from what Fineract answers and from nothing else;
- the counts: customers by legal form and state, accounts by product, currency and state, transactions by business date and kind;
- the sums, for each currency: the transactions of each kind, the balances, the amounts on hold, and the interest earned and not yet posted;
- the trial balance, for each currency, from Fineract's own report `Trial Balance Table`;
- four checks for each currency, the roadmap's among them: the accounts' balances add up to the GL account for customer deposits;
- one more verb of the command, `report`, which writes the text to standard output and writes nothing to Fineract;
- live checks of the report;
- a section of `legacy/README.md`.

It makes the choices the roadmap left to it (LG roadmap, section 7), and some the roadmap did not expect:

| Row | Choice | Rule |
|---|---|---|
| 3 | What "the same bank" means for the report: the same text, byte for byte. Two lines of it stand for the customer numbers and the account numbers, each as a count and a SHA-256, so that the closing demo compares the account number of every account by comparing two files. | R18, R19 |
| 8 | No figure needs Fineract's database. Every figure comes through Fineract's API. | R1 |
| Item LG5 | The report is made of a quiet Fineract: one that holds nothing dated after the business date it last closed. Most of what Fineract says of an account it says as it stands now, and not as at a date. | R4 |
| Item LG5 | Interest earned and not yet posted is not one figure as at one date. Fineract works it out for an account when that account is written to, and not at the end of a day. The report gives what Fineract holds, and says as at which dates. | R13 |
| Item LG5 | Four checks, where the roadmap names one. The other three cost no further figure: each compares two figures the report has anyway. | R16 |
| LG4 R2 | The trial balance comes from Fineract's own report, which needs no job. The job `TBL_UDET` is never started. The balances that `ACC_RBAL` gives the journal entries are the second figure of one of the checks. | R14, R15 |

LG5 leaves these to later items:

- the form of control totals in a control file, and which figures of the report a batch needs: [MG9](mg9-transform-and-package.md) R17, which has built it;
- each account's interest earned as at one date. An extract needs it as much as a control total does. What makes Fineract work it out for every account on one date is for MG4 (R13);
- a figure for each account. The balance of each account is a layer of the migration reconciliation of its own, and the report gives sums;
- a report of a Fineract that is not quiet, and a report as at an earlier closed date: the item that first needs one;
- verifying what this spec takes from Fineract as seen: LG6;
- a report of a bank much larger than the default one (R23);
- a report as a part of `rebuild`. The closing demo asks for the report as a step of its own.

## Rules

The words of LG1 to LG4 hold here: the tooling, an answer, a refusal, a failure, an error code, `<CUR>`, a job, an advance, closed. Words added below.

- **The control report**, or **the report**, is the text of R18. Fineract has reports of its own, which its image brings and which are run through its API. Where this spec means one of those it says **Fineract's report**.
- `D` stands for the date the report is as at: the latest business date Fineract has closed (R3).
- **The open date** is the business date Fineract has, the day after `D`.
- Fineract is **quiet** when it holds nothing dated after `D` (R4).
- A **figure** is a count or an amount of the report.
- A **kind** is what Fineract calls a transaction: its `transactionType.code` without the beginning `savingsAccountTransactionType.`, as in `deposit` and `withholdTax`.
- A **state** is what Fineract calls the status of a customer or of an account: its `status.code` without the beginning `clientStatusType.` or `savingsAccountStatusType.`, as in `active` and `closed`.
- A transaction **moves money** when it is not reversed and is neither a hold nor a release (R10).
- A **check** compares two figures that Fineract gives by two ways. It **agrees** or it **differs** (R16).

### The report

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The control report** says what Fineract holds as at `D`: counts (R8 to R10), sums (R11 to R13), the trial balance (R14) and the checks (R16). Making it is one operation of the tooling, which the verb `report` calls (R20). The operation reads and never writes: every request it sends is a `GET`. Every figure comes through Fineract's API: the lists of customers and of accounts, the search of an account's transactions, Fineract's report `Trial Balance Table`, and the journal entries. No figure needs Fineract's database, and the tooling does not read it. | LG roadmap, item LG5, principle 1 and section 7 row 8 | Tests; review |
| R2 | **The report knows nothing of the generator.** Its code reads no input of a bank, no plan, no dirty data list and no generator reference, and names neither the default bank nor the stretch. It reports whatever bank Fineract holds, whoever wrote it. It does take four things from the reference data of LG2, which is not the generator's: the currency table, for the decimal places of an amount (LG2 R2); the chart of accounts, for the sixteen `glCode`s, the currency of each, and that `2010-<CUR>` is the GL account for customer deposits (LG2 R3 and R4); the date 2009-01-01, the opening date of Fineract's one office (LG2 R6); and the name of the type of a tax number (LG2 R10). A test of the report may read a plan, to know what the report should say. | LG roadmap, principle 4 | Tests; review |
| R3 | **As at `D`.** The report reads `GET /businessdate`. `D` is the date of the entry `COB_DATE`: the latest business date that Fineract has closed (LG4 R15). When Fineract has no business date, or the answer has no `COB_DATE`, the report is refused, and the refusal says that `open` comes first. After `open` and before the first advance, `D` is the day before the first business date: the report is then the report of an empty bank, and is not refused. The report takes no date as an argument and is never made as at another date. | LG roadmap, item LG5: "as at a business date that Fineract has closed"; LG4 R15 | Tests |
| R4 | **A quiet Fineract.** What Fineract says of an account it says as it stands now: its state, its balance, its amount on hold. None of these can be asked for as at a date. So they are as at `D` only when nothing has happened since `D` was closed, and the report is made of a quiet Fineract: after an advance, and before anything is booked on the open date. The report looks for four things, and is refused at the first it finds: a journal entry dated after `D`; a customer whose `timeline` holds a date after `D`; an account whose `timeline` holds a date after `D`; a transaction of any kind whose `date` is after `D`. The refusal names what was found, by its customer number, its account number or its date, and says that the report is made after an advance and before the next business date is booked. A transaction that was booked after the advance of `D` and dated `D` or earlier, which is a back-dated one, is not dated after `D`, and the report is not refused for it: Fineract counts it on its date, and so does the report (see "What these rules do not see"). | LG roadmap, item LG5; LG4 R15 | Tests |
| R5 | **What is read**, in this order, one request at a time (LG3 R24). `GET /businessdate` (R3). `GET /journalentries` for one entry dated after `D` (R4). `GET /glaccounts`, for Fineract's id and type of each GL account. `GET /savingsproducts`, for the short name of each product. `GET /clients`, page after page (R6). For each customer, in the order of the list, its identifiers ([MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) R34). `GET /savingsaccounts`, page after page. For each account, in the order of the list, the search of its transactions, page after page. Fineract's report `Trial Balance Table` (R14). For each GL account of the chart, in the order of LG2 R3's table, NZD first, its latest journal entry, by two reads (R15). The exact requests are under "Routes and wire shapes". Fineract's ids are taken from these answers in the same run and are written nowhere (LG2 R1). | LG2 R1; LG3 R24 | Tests |
| R6 | **Lists and pages.** A list is read with `orderBy=id`, `sortOrder=ASC` and a `limit` of 200, until the report holds as many entries as the answer's total says: `totalFilteredRecords` for customers and accounts, `total` for a search. In the lists of customers and of accounts `offset` counts entries, so the pages are at 0, 200, 400. In the search `offset` counts pages, so they are at 0, 1, 2: this was seen. A total that changes from one page to the next, or a page that brings an entry twice, means that Fineract was written to while it was read: the report fails and says so. | LG4 R10 | Tests |
| R7 | **Amounts.** An amount in Fineract's JSON is read as a decimal from its text, exactly, and never through binary floating point (LG2 R18). The report adds amounts exactly and rounds nothing. It writes an amount with the decimal places of its currency, with a point, with no sign for thousands, and with `-` before an amount below zero. An amount or a sum that needs more decimal places than its currency has is written with them, up to the six that Fineract gives, as far as they are not zeros: `4919.204` (MG6 R35). A currency that the currency table does not have is a refusal. An amount Fineract leaves out of an account's `summary` is zero. | LG2 R2 and R18; ADR 0004 point 3, as a habit | Tests |

### The figures

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R8 | **Customers.** Every customer that `GET /clients` lists is counted, by its legal form and its state. The legal form is `legalForm.code` without the beginning `legalFormType.`: `person` or `entity`. A customer with no legal form is counted under `none`. Besides, the report gives the number of customers that have an external id, and the SHA-256 of those external ids (R18). In the legacy bank the external id of a customer is its customer number (LG3 R5). | LG roadmap, item LG5 | Tests |
| R9 | **Accounts.** Every account that `GET /savingsaccounts` lists is counted, by the short name of its product, its currency (`currency.code`) and its state. The short name is the one `GET /savingsproducts` gives for the account's `savingsProductId`. Besides, the report gives the number of accounts that have an external id, and the SHA-256 of those external ids. In the legacy bank the external id of an account is its account number (LG2 R24). Fineract's own `accountNo` is not read (LG2 R25). | LG roadmap, item LG5 and section 7 row 3; LG2 R24 and R25 | Tests |
| R10 | **Transactions.** The report reads every transaction of every account, whatever its kind and whatever its date: the search is given no date. It counts the transactions that are not reversed (`reversed` false) by their business date and their kind. The business date of a transaction is its `date`, the date from which it counts, and not its `submittedOnDate`. A transaction that is reversed is counted apart, by the same two, and is in no sum. A hold has the kind `onHold` and a release the kind `release`. They are transactions for Fineract and are counted as such, and they move no money. The report gives a kind the name Fineract gives it, and knows none by heart but these two. | LG roadmap, item LG5 | Tests |
| R11 | **Sums of transactions.** For each currency and each kind, the number of transactions that are not reversed and the sum of their `amount`s. The currency of a transaction is the currency of its account. Four of these lines are the roadmap's sums: `deposit`, `withdrawal`, `interestPosting` for interest posted and `withholdTax` for tax withheld. `onHold` and `release` give the amounts set aside and given back. | LG roadmap, item LG5 | Tests |
| R12 | **Balances and holds.** For each currency of the currency table: the number of accounts in that currency, in any state, and the sum of their `summary.accountBalance`; and the number of accounts whose `savingsAmountOnHold` is above zero, and the sum of those amounts. These are Fineract's own figures for each account. The report does not work a balance out from the transactions: it checks that the two agree (R16). | LG roadmap, item LG5 | Tests |
| R13 | **Interest earned and not yet posted.** For each currency of the currency table, the sum of `summary.interestNotPosted` over its accounts. Under cash accounting this figure is not in the GL (LG2 R9). Fineract works it out for an account when money moves on that account, by a deposit, a withdrawal or a `postInterest`, up to the business date of that moment, and keeps it with that date, `summary.lastInterestCalculationDate`. A hold and a release do not make it work the figure out. It does not work it out again when a business date ends. So in a bank that has gone on for some days the figure of one account is as at one date and the figure of the next as at another, and their sum is as at no date. The report does not hide this and does not mend it. Under the sum it gives, for each such date, the number of accounts whose figure is as at that date and the sum of their figures, and the same for the accounts that have no such date. It works out no interest itself: a copy of Fineract's arithmetic would be a second place for it (LG3 R11). It follows, and was not seen as such, that after an advance that posted interest and before the next booking every account with a balance is as at that one date, and the sum then means what its name says. The same holds after an advance that was made with `calculate-interest` ([MG4](mg4-the-extract.md) R12), as the last advance of a `rebuild` is: in a baseline every active account that has earned is as at the last business date. An account that was closed keeps the date that it had (LG6 R84). | LG roadmap, item LG5; LG2 R9 | Tests; live checks |
| R14 | **The trial balance** is read from Fineract's report `Trial Balance Table`, for the office `1`, from 2009-01-01 to `D`. The report has one row for each GL account that has a journal entry in that time. A row gives the account's `glcode` and one figure: under `debit` for an asset and an expense, which is its debits less its credits, or under `credit` for a liability, an income and an equity account, which is its credits less its debits. The control report gives one line for each of the sixteen GL accounts of the chart, with the side and the figure of its row. An account with no row has the figure zero, on the side of its type in `GET /glaccounts`. Then, for each currency, it gives the sum of the debit figures and the sum of the credit figures of that currency's eight accounts. The control report is refused when Fineract's list of GL accounts is not exactly the sixteen of the chart, when a row names a `glcode` that the chart does not have, and when a row has both figures or neither. A "Not used" account (LG2 R5) is in the report like any other: its line shows whether Fineract has booked something the legacy bank does not do. | LG roadmap, item LG5; LG2 R3 to R5 | Tests; live checks |
| R15 | **Running balances.** For each GL account of the chart the report reads one journal entry with its running balance (`runningBalance=true`): of the entries dated up to `D` the one that is latest by date, and among those of that date the one with the highest id. It takes two reads: the first gives the date, and the second is not sent for a GL account with no entry (MG6 R37). In a bank that holds back-dated entries the entry with the highest id of all carries another balance (LG6 R43 and R81). The job `ACC_RBAL`, which every advance runs, gives each entry the balance of its GL account after it (LG4 R2 and R11). The figure is `organizationRunningBalance`, and it counts only when `runningBalanceComputed` is true. It is not written into the control report. It is the second figure of the check `running-balances` (R16). | LG4 R2, R11 and R15 | Tests; live checks |

### The checks

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R16 | **The checks.** For each currency of the currency table the report makes the four checks of the table below, and writes one line for each: the currency, the name of the check, and `agrees` or `differs`. Two figures agree when they are equal as decimals. There is no tolerance. The roadmap asks for `deposits`. The other three compare figures that the report has in any case. | LG roadmap, item LG5 and closing demo, step 2 | Tests; live checks |
| R17 | **A check that differs** does not stop the report. The whole text is written, with `differs` in the line of that check. On standard error the tooling writes one line for each check that differs: the currency, the name, and both figures, and for `running-balances` the `glCode` of each GL account concerned. The verb then exits with `3`, which no other verb uses (MG6 R36). A bank in which a check differs is looked into before anything is taken from it. In a bank with dirty data `deposits` and `movements` differ on purpose, by what `corrupt` wrote. A batch takes its control totals from a report in which `deposits` or `movements` differs, because a cleansing rule may change a balance and says by how much. From one in which `trial-balance` or `running-balances` differs it takes none ([MG9](mg9-transform-and-package.md) R21). | LG roadmap, item LG5 | Tests |

The checks (R16). Each is made for one currency.

| Name | Agrees when | What it would show |
|---|---|---|
| `trial-balance` | The sum of the debit figures of the currency's eight GL accounts equals the sum of their credit figures (R14). | An entry with one side, or an entry in a GL account of another currency (LG2 R4). |
| `deposits` | The sum of the accounts' balances in the currency (R12) equals the figure of `2010-<CUR>` (R14). | That the accounts and the GL have gone apart: the subledger does not agree with the GL. |
| `running-balances` | For each of the currency's eight GL accounts: when the account has an entry dated up to `D`, the running balance of R15 is there and equals the account's figure of R14; when it has none, the figure of R14 is zero. | That `ACC_RBAL` has not run since the last entry, so the date was not closed as LG4 R15 says, or that Fineract's two ways of adding up its GL give two results. |
| `movements` | The sum of the `amount`s of the currency's transactions that move money, those with the `entryType` `CREDIT` added and those with `DEBIT` taken away (R10), equals the sum of the accounts' balances in the currency (R12). | A balance that its account's transactions do not explain. |

### The text

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R18 | **The form.** The control report is text in UTF-8. Each line ends with a line feed, and its fields are separated by one space. The kinds of line come in the order of the table below. Within one kind, the lines are in the ordinal order of their text. A line whose count would be zero is left out, except for the lines the table marks "always". A date is written `yyyy-MM-dd`, and an amount as R7 says. A SHA-256 is that of the external ids, each followed by a line feed, in ordinal order, in UTF-8, written as 64 hexadecimal digits in lower case. The first line gives the number of the form, `2`: a change to the form changes that number, and MG6 R34 made it `2`. The migration tool reads this form by a reader of its own (MG9 R18 and R19), so a change of the form is a change of both. | LG roadmap, item LG5: "One file in a fixed form" | Tests |
| R19 | **The same bank, the same text.** The text holds nothing that differs between two builds of the same bank: no id that Fineract gave, no `accountNo`, no time of the system time, no name of a customer, of a user or of a machine, and no figure taken from the order in which Fineract happened to answer. So two rebuilds give the same text, byte for byte, and the closing demo compares two files. A live check holds the SHA-256 of the baseline's text (R24). A change to the tooling that moves that figure has changed the baseline or the form, and is made on purpose, in the commit that also changes the figure in the check. | LG roadmap, section 7 row 3, principle 3 and closing demo, step 3; LG4 R20 | Live checks; by hand; the closing demo |

The lines of the control report, in their order (R18).

| Line | Fields after the first word | When |
|---|---|---|
| `control-report` | The number of the form: `2`. | Always, once. |
| `as-at` | `D`. | Always, once. |
| `customers` | Legal form, state, count (R8). | For each legal form and state that occurs. |
| `customer-numbers` | Count, SHA-256 (R8). | Always, once. |
| `tax-numbers` | Count of the customers that have an identifier of the type `IRD number`, whatever its text (MG6 R34). | Always, once. |
| `accounts` | Short name of the product, currency, state, count (R9). | For each of the three that occurs. |
| `blocked` | Fineract's sub-status, such as `blockDebit`, and the count of accounts that have it (MG6 R34). | For each sub-status that occurs and is not `none`. |
| `account-numbers` | Count, SHA-256 (R9). | Always, once. |
| `transactions` | Business date, kind, count (R10). | For each date and kind that occurs. |
| `reversed` | Business date, kind, count of reversed transactions (R10). | For each date and kind that occurs. |
| `sum` | Currency, kind, count, amount (R11). | For each currency and kind that occurs. |
| `balances` | Currency, count of accounts, amount (R12). | Always, for each currency. |
| `on-hold` | Currency, count of accounts with an amount on hold, amount (R12). | Always, for each currency. |
| `interest-not-posted` | Currency, amount (R13). | Always, for each currency. |
| `interest-as-at` | Currency, the date or `none`, count of accounts, amount (R13). | For each currency and date that occurs. |
| `gl` | `glCode`, `debit` or `credit`, amount (R14). | Always, for each of the sixteen GL accounts. |
| `trial-balance` | Currency, sum of the debit figures, sum of the credit figures (R14). | Always, for each currency. |
| `check` | Currency, name, `agrees` or `differs` (R16). After `differs`, what it compared: for `trial-balance`, `deposits` and `movements` the two figures, in the order in which the table of the checks names them, and for `running-balances` the `glCode` of each GL account whose two figures differ (MG6 R34). | Always, four for each currency. |

The control report of the baseline of the default bank, as these rules give it from what Fineract answered on 2026-12-20 (see below), in form `2` and with the tax numbers of [MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) since 2026-12-30. It is a sample of that day, and not the report of the baseline as it is now: since MG4 a rebuild has Fineract work out the interest of every account in its last advance, so that report has 194 lines, and `interest-not-posted NZD 439.74` in the place of the 203.60 below. The sample has 201 lines. Its 133 lines of `transactions` are left out here, but for the first three and the last four:

```
control-report 2
as-at 2026-12-05
customers entity active 3
customers person active 134
customer-numbers 137 683f6cca4bec5021e89dfe135772bc40e42d46059612b1657f300b8420332134
tax-numbers 137
accounts CNZD NZD active 3
accounts CUSD USD active 3
accounts SNZD NZD active 125
accounts SNZD NZD closed 9
accounts SUSD USD active 27
accounts SUSD USD closed 3
account-numbers 170 cd5b84c5331a8f50ce9da2b0ff8d599932d76c78c402781fd527fc0c0cc85eea
transactions 2026-11-01 deposit 104
transactions 2026-11-01 onHold 3
transactions 2026-11-01 withdrawal 10
…
transactions 2026-12-05 deposit 25
transactions 2026-12-05 onHold 1
transactions 2026-12-05 release 4
transactions 2026-12-05 withdrawal 13
sum NZD deposit 581 4633805.93
sum NZD interestPosting 119 1493.36
sum NZD onHold 70 84745.12
sum NZD release 65 73211.93
sum NZD withdrawal 364 2213110.20
sum NZD withholdTax 114 261.35
sum USD deposit 187 3599888.85
sum USD interestPosting 27 100.23
sum USD onHold 28 85437.67
sum USD release 26 79338.34
sum USD withdrawal 119 1844061.07
sum USD withholdTax 26 17.51
balances NZD 137 2421927.74
balances USD 33 1755910.50
on-hold NZD 5 11533.19
on-hold USD 2 6099.33
interest-not-posted NZD 203.60
interest-not-posted USD 19.24
interest-as-at NZD 2026-12-01 61 44.73
interest-as-at NZD 2026-12-02 11 13.84
interest-as-at NZD 2026-12-03 15 36.22
interest-as-at NZD 2026-12-04 13 34.89
interest-as-at NZD 2026-12-05 21 73.92
interest-as-at NZD none 16 0.00
interest-as-at USD 2026-12-01 13 3.46
interest-as-at USD 2026-12-03 5 4.33
interest-as-at USD 2026-12-04 4 6.09
interest-as-at USD 2026-12-05 4 5.36
interest-as-at USD none 7 0.00
gl 1010-NZD debit 2420695.73
gl 1010-USD debit 1755827.78
gl 1900-NZD debit 0.00
gl 1900-USD debit 0.00
gl 2010-NZD credit 2421927.74
gl 2010-USD credit 1755910.50
gl 2030-NZD credit 261.35
gl 2030-USD credit 17.51
gl 2900-NZD credit 0.00
gl 2900-USD credit 0.00
gl 4900-NZD credit 0.00
gl 4900-USD credit 0.00
gl 5010-NZD debit 1493.36
gl 5010-USD debit 100.23
gl 5900-NZD debit 0.00
gl 5900-USD debit 0.00
trial-balance NZD 2422189.09 2422189.09
trial-balance USD 1755928.01 1755928.01
check NZD deposits agrees
check NZD movements agrees
check NZD running-balances agrees
check NZD trial-balance agrees
check USD deposits agrees
check USD movements agrees
check USD running-balances agrees
check USD trial-balance agrees
```

The same figures can be followed by hand. In NZD the deposits less the withdrawals are 2,420,695.73, the figure of `1010-NZD`, Settlement. With the interest posted and less the tax withheld, that is 2,421,927.74: the balances, and the figure of `2010-NZD`. The interest posted is the figure of `5010-NZD` and the tax withheld that of `2030-NZD`. The amounts held less the amounts released are 11,533.19, the amounts on hold. The same holds in USD.

For the tests of the SHA-256: that of the six account numbers of the corporate customers (LG3 R6) is `173b0aa3808cb8b10d38da123ef2df7bbb639b9d49995542943544bff79f7c84`, and that of no number at all is `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855`.

### `report`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R20 | **The verb `report`**, with no argument, writes the control report to standard output: `dotnet run --project legacy/src/Tooling -- report`. Standard output holds the text of R18 and nothing else, as with `plan` (LG3 R20), so the shell keeps it as a file: `report > <file>`. The tooling itself writes no file. Its exit codes are those of LG1 R19, and it uses the client as LG1 R15 says. With one argument too many it exits with `2`. It does not start Fineract and makes no password: when Fineract cannot be reached, or the password store has no `api` password, it fails and says that `start` comes first. It exits with `0` when the report was made and every check agrees, and with `3` when it was made and a check differs (R17). | LG roadmap, item LG5 | Tests |
| R21 | **Refused, and failed.** The text is written only when every read has ended: a report is whole or it is not there. When the report is refused (R3, R4, R7, R14), or a request ends in a refusal or a failure, the verb writes nothing to standard output, says on standard error what stopped it, and exits with `1`. It does not try a request again (LG1 R18). Nothing is left behind, because nothing was written: the way on is `report` again, after whatever the refusal named. | LG1 R18 and R19 | Tests |
| R22 | **Reads only; time and chance.** In the whole of the report's code no request is anything but a `GET`, and none carries an `Idempotency-Key`. A report does not make a Fineract less of a baseline: after it the bank is what it was. The tooling reads no clock for the report but for the client's time limit, waits for nothing, and draws no random number (LG1 R21). The one date it sends that Fineract did not give it is 2009-01-01. | LG roadmap, principles 2 and 3; LG1 R21 | Tests; review |
| R23 | **How long a report takes.** About half a minute is expected for the baseline, from what was seen while this spec was written: the 170 searches, one for each account, took 28.5 seconds one after the other, 0.17 seconds each, and each of the 23 other requests from 0.11 to 0.25 seconds. A report asks one request of Fineract for each account, so its time grows with the number of accounts and not with their history, as long as an account has no more than 200 transactions. These figures are expected, not tested. They are measured by hand (see the test list) and written into `legacy/README.md`. | LG roadmap, section 7 row 12 | By hand |

### Live checks and documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R24 | **Live checks.** The live checks of LG5 are run as LG1 R4 says, against a Fineract that is quiet: one that `rebuild` built, or one whose open date has nothing booked on it. They write nothing. They show that the real Fineract answers in the shapes the canned responses have, that every check of the report agrees on it, and, when it is the baseline, that its report is the one the check holds. The check holds the SHA-256 of the report of a baseline that was built since `rebuild` asks for the interest in its last advance (MG4 R13): an older baseline gives another report. | LG roadmap, principle 7; LG1 R4 | Live checks |
| R25 | **Documents.** `legacy/README.md` says: what the control report is and what it is for; that `report` writes it to standard output and writes nothing to Fineract; that it is made after an advance and before the next business date is booked, and what it says when Fineract is not quiet; the kinds of line, in one table; the four checks, and what to do when one differs; what the lines of interest mean, and why their sum is as at no one date; that a file with a report is kept outside the repository, as a backup is; how two reports are compared; and how long a report was seen to take. LG1 R19 and LG1 R33 name twelve verbs from then on, and fourteen since MG6. | LG roadmap, item LG5 | Review |

What this spec takes from Fineract as seen. Everything below was seen on 2026-12-20, on the pinned image, through its API, on a baseline that `rebuild` had built: its business date was 2026-12-06 and its close-of-business date 2026-12-05. Every request was a `GET`. Nothing was written, so that Fineract was still the baseline afterwards. Each observation that a rule relies on is named here for LG6 to verify (LG roadmap, section 8).

- **Fineract's reports** (R14). `GET /reports` lists the reports the image brings. `Trial Balance Table` is one of them, in the category "Accounting", with three parameters: a start date, an end date and an office. Its SQL, which the same route shows, adds up the journal entries of each GL account whose `entry_date` is between the two dates. It gives debits less credits under `debit` for the types 1 and 5, and credits less debits under `credit` for the types 2, 3 and 4. It takes every office when the office is `1`. It does not look at the currency of an entry. It needs no job, and it ran on PostgreSQL, where `GET /glaccounts?fetchRunningBalance=true` did not (LG4).
- **Running it** (R14). `GET /runreports/Trial%20Balance%20Table?R_officeId=1&R_startDate=2009-01-01&R_endDate=2026-12-05&genericResultSet=false` answered an array of eight rows, one for each GL account with an entry, in the order of their `glcode`, each with `glcode`, `name`, `debit` and `credit`, one of the last two `null`. The eight "Not used" accounts had no row. With the end date 2026-11-30 it answered four rows: the interest of November is dated 2026-12-01. With the end date 2026-10-31 it answered `[]`. Without `genericResultSet=false` the answer has `columnHeaders` and `data`, each row an array. An answer took from 0.14 to 0.23 seconds.
- **The two figures of the GL agree** (R15, R16). For each of the sixteen GL accounts, `GET /journalentries` with `glAccountId`, `toDate=2026-12-05`, `limit=1`, `orderBy=id`, `sortOrder=DESC` and `runningBalance=true` gave the entry with the highest id, `runningBalanceComputed` true, and an `organizationRunningBalance` equal to the figure of Fineract's report: 2,420,695.73 for `1010-NZD`, 2,421,927.74 for `2010-NZD`, 261.35 for `2030-NZD`, 1,493.36 for `5010-NZD`, and likewise in USD. For a "Not used" account the answer was `{"totalFilteredRecords":0,"pageItems":[]}`. So it was for a `glAccountId` that no GL account has: not a refusal. An entry carries the code of its currency. Fineract held 3,062 journal entries.
- **Nothing after `D`** (R4). `GET /journalentries?fromDate=2026-12-06&dateFormat=yyyy-MM-dd&locale=en&limit=1` answered no entry and a `totalFilteredRecords` of zero.
- **The list of customers** (R8). `GET /clients?offset=0&limit=200&orderBy=id&sortOrder=ASC` answered 137 customers in the order of their ids, with `totalFilteredRecords` 137: 134 persons and 3 entities, all active. Each entry has `externalId`, `status`, `legalForm`, `activationDate` and `timeline`. An `offset` of 200 was answered with no entry and the same total.
- **The list of accounts** (R9, R12). It answered 170 accounts, the closed ones among them: 125 active and 9 closed on `SNZD`, 27 and 3 on `SUSD`, and 3 on each corporate product. Each entry has `savingsProductId`, `currency`, `status`, `timeline`, `savingsAmountOnHold` and `summary`. The `summary` of an account that held money has `accountBalance`, `availableBalance`, `totalDeposits`, `totalWithdrawals`, `totalInterestPosted`, `totalWithholdTax`, `interestNotPosted` and `lastInterestCalculationDate`. That of an account that never held money has no `totalDeposits` and no `totalWithdrawals`. The entry has no short name of its product: `GET /savingsproducts` gives it.
- **The search of an account's transactions** (R6, R10). `GET /savingsaccounts/{id}/transactions/search` names the account by Fineract's id as well as by its external id (LG3). With no date it gave every transaction of the account. `orderBy=id&sortOrder=ASC` put them in the order of their ids. Without these they came by date, latest first. `offset=1&limit=5` gave the sixth to the tenth transaction, and `offset=50&limit=50` on an account of 76 gave none: `offset` counts pages here. A `limit` of 500 was taken. The account with the most transactions had 76. The 170 accounts held 1,726 transactions, none reversed, and none with a `submittedOnDate` other than its `date`.
- **The accounts explain themselves** (R16). For every one of the 170 accounts, the credits less the debits of its transactions that move money equalled its `summary.accountBalance`; its holds less its releases equalled its `savingsAmountOnHold`; and the balance less that amount equalled its `summary.availableBalance`. The sums of `totalDeposits`, `totalWithdrawals`, `totalInterestPosted` and `totalWithholdTax` over the accounts of a currency equalled the sums of the transactions of those kinds.
- **Interest earned and not yet posted** (R13). `99-0001-0000037-000` had a deposit on 2026-12-05, and its `summary` gave `lastInterestCalculationDate` 2026-12-05 and `interestNotPosted` 1.40: four days on 2,335.28 and one day on 4,658.25, at 0.01% a day, which is 1.399937. `99-0001-0000045-000` was last written to by the `postInterest` of 2026-12-01, and gave 2026-12-01 and 0.80: one day on its balance of 7,970.95, though four more days had ended. Of the 152 active accounts on the savings products, 74 were as at 2026-12-01, 11 as at 2026-12-02, 20 as at 2026-12-03, 17 as at 2026-12-04 and 25 as at 2026-12-05. Five had no such date, and neither had any corporate or closed account. Four of the five had been given an interest posting of nothing on 2026-12-01 (see below), and had no date after it. An account whose last transaction was a hold or a release was as at the date of its last deposit, withdrawal or interest posting: there were eleven such. The figure counts the day of its date: on the date an account is first paid into, it is one day's interest (LG4).
- **An interest posting of nothing** (R10, R11). On 2026-12-01, `postInterest` gave each of the six active accounts on a savings product that had never held money a transaction "Interest posting" with the amount `0.000000`: one transaction, no tax beside it and no journal entry. So NZD has 119 interest postings and 114 of tax, and `5010-NZD` has 114 entries. LG4 says that Fineract posts nothing to an account that has earned nothing. That holds for an account on a corporate product, where the rate is zero. On a savings product Fineract posts an amount of zero. Two of the six accounts were closed afterwards, on 2026-12-03 and 2026-12-04, with that transaction on them.
- **Refusals** (R21). A report that does not exist: the status `404` and the error code `error.msg.resource.not.found`, with `error.msg.report.name.not.found` in `errors`. `Trial Balance Table` without its dates: the status `400` and `validation.msg.validation.errors.exist`, with one `error.msg.report.missing.parameter` for each date.

What these rules do not see:

- **Interest as at `D`.** R13 gives what Fineract holds, and Fineract holds each account's interest as at the date that account was last written to. No request that only reads makes Fineract work it out again. Fineract's description of its API has a command for one account, `calculateInterest`, which it says works out the interest earned up to today and posts nothing. It was not tried here: it writes, and this spec was written on a baseline. [LG6](lg6-verifying-fineracts-behaviour.md) tried it: it brings the figure of one account up to the business date and adds no transaction (LG6 R21 and R48). To send it for every active account in every advance would cost about as much as the interest of a first day of a month does, which was 32 seconds for 152 accounts (LG4 R21), on each of the 35 business dates of a rebuild. [MG4](mg4-the-extract.md), whose extract needs each account's interest as at one date, decided where that work is done: an advance sends it for every active account when it is asked to, by the word `calculate-interest`, and `rebuild` asks in its last advance (MG4 R12 and R13). So the figures of a baseline are as at one date. After an advance without the word they are as this item says, and the report still shows which date each figure has.
- **Writes during a report.** A report takes half a minute and is not one consistent picture: Fineract's API offers none. The tooling is the only writer while the baseline is built, and the report is made when it has ended. A write that lands between the read of the accounts and the read of the GL shows as a check that differs, or as a total that changed (R6), and not always.
- **A back-dated transaction.** One that is booked after the advance of `D` and dated `D` or earlier is in the report, on its date. Its journal entries have no running balance until the next advance, so the check `running-balances` differs until then. The baseline has none. LG6 made one, and saw more: after the job has run, the entry with the highest id is the back-dated one, and it carries the balance as at its date, not the last balance of its GL account (LG6 R43). So on a bank that holds a back-dated entry `running-balances` differs after an advance too, and R15 is right only for a bank with nothing back-dated, which the baseline is. The item that first builds a bank with back-dated entries changes R15 to read the entry that is latest by date. MG6 did (its R37).
- **A reversed transaction.** The report counts it apart and leaves it out of every sum (R10), on Fineract's word `reversed`. LG6 saw what Fineract does to a transaction that was undone: it is marked in place, the balance is worked out again, and two journal entries are added that cancel its first two (LG6 R33 and R34). So the sums, the GL and the check `movements` agree without it, and these rules stand. A `reverse` adds a transaction that the search of an account's transactions does not list (LG6 R39): the report does not see it, and nothing sends `reverse` (LG6 R54). An undo that is made after the advance of `D`, of a transaction dated `D` or earlier, is in the report like a back-dated transaction: R4 does not look for it, and the balances and the GL are then those after the undo. The extract of a migration refuses such a bank, by the journal entries that the undo adds ([MG4](mg4-the-extract.md) R10).
- **A kind the report has no name for.** A transfer, a fee, a charge: the legacy bank has none (LG2). The report would count and add each under Fineract's name for it, and `movements` would take its `entryType` for its direction. That was not seen.
- **An entry in the wrong currency.** Fineract's report adds the amounts of a GL account whatever their currency (LG2 R4). An entry in USD in `2010-NZD` is added to it as if it were NZD. Two checks would be expected to differ, `deposits` and `trial-balance`, and the report could not say why.
- **An entry dated before 2009-01-01.** Fineract's report starts there (R14). Fineract was not asked whether it would take an earlier date.
- **What the lists leave out.** The report counts what `GET /clients` and `GET /savingsaccounts` list. The baseline has no closed customer, so whether Fineract lists one was not seen. Loans, fixed deposits, shares and whatever else Fineract can hold are not read: the bank has none.
- **Whether Fineract is right.** The checks show that Fineract agrees with itself. They do not show that an amount of interest or of tax is the right one: that is LG6's and MG8's.
- **One account.** The report gives sums. Two banks with the same sums and other balances for two accounts have the same report, unless a count or a date moves with them. Balance by account is a layer of the migration reconciliation of its own (MG).
- **A larger bank.** One request for each account: at the speed seen, about 50 minutes for 17,000 accounts. The item that builds a larger bank (LG3 R2) looks at this again, and at row 8 of the roadmap with it.
- **Two builds on two machines, or on two images.** R19 is shown on one machine, by two rebuilds. Nothing in the rules depends on the machine. A new image is a new baseline until the checks of LG6 have run.
- **A hand on the file.** The text has no signature and no hash of itself. A control file holds its SHA-256 ([MG9](mg9-transform-and-package.md) R17).

## Domain types

All in `Tooling`, and all the tooling's own.

| Type | What it is | What it keeps |
|---|---|---|
| An exact amount | A decimal and a currency of the currency table (R7). | Adding two of one currency gives their exact sum, and adding two of different currencies is refused. Its text has the decimal places of its currency, and more only as far as the amount needs them. |
| A count by key | The number of things that share the fields a line names: a legal form and a state, or a business date and a kind (R8 to R11). | A key occurs once. A count is above zero, or its line is one the form always has. |
| A digest | A count and the SHA-256 of external ids (R8, R9, R18). | The same ids in any order give the same digest. No id gives the count zero and the SHA-256 of nothing. |
| A GL figure | A `glCode` of the chart, a side, and an amount in the currency of that GL account (R14). | The side is debit or credit. An account with no row has the amount zero. |
| A check | A currency, a name, and the two figures it compared (R16). | It agrees exactly when the two are equal. `running-balances` holds two figures for each GL account, and agrees when every pair does. |
| The control report | `D`, and the figures and checks of R8 to R16. | Its text is the form of R18: the kinds of line in their order, the lines of a kind in ordinal order. The same figures give the same text. It differs when at least one check does. |
| What a report found | Made, or refused with its reason (R3, R4, R7, R14). | Exactly one of the two. A report that was made has every figure. |

## Routes and wire shapes

These are Fineract's routes and shapes, not the bank's. They are what Fineract 1.16.1 sent on 2026-12-20, and the canned responses of `Tooling.Tests` are made from them. Paths are below the base address of LG1 R9. An error body has the shape LG1 gives. Every request is a `GET`.

What the report reads (R5), in order:

| Request | Body of the answer, as far as the report reads it |
|---|---|
| `/businessdate` | As LG4 gives it. `D` is the date of the entry whose `type` is `COB_DATE`. |
| `/journalentries?fromDate=2026-12-06&dateFormat=yyyy-MM-dd&locale=en&limit=1` | `{"totalFilteredRecords":0,"pageItems":[]}` on a quiet Fineract. The date is the day after `D`. |
| `/glaccounts` | An array of sixteen GL accounts, each as LG2 gives it. The report reads `id`, `glCode` and `type.id`. |
| `/savingsproducts` | An array. An entry has `id` and `shortName` (LG2). |
| `/clients?offset=0&limit=200&orderBy=id&sortOrder=ASC` | `{"totalFilteredRecords":137,"pageItems":[ … ]}`. An entry is shown below. |
| `/clients/6/identifiers` | An array, as MG6 gives it. The report reads `documentType.name`. |
| `/savingsaccounts?offset=0&limit=200&orderBy=id&sortOrder=ASC` | `{"totalFilteredRecords":170,"pageItems":[ … ]}`. An entry is shown below. |
| `/savingsaccounts/7/transactions/search?offset=0&limit=200&orderBy=id&sortOrder=ASC` | `{"total":11,"content":[ … ],"pageable":{ … }}`. An entry of `content` is as LG3 and LG4 give it. The report reads `transactionType.code`, `entryType`, `date`, `amount` and `reversed`. |
| `/runreports/Trial%20Balance%20Table?R_officeId=1&R_startDate=2009-01-01&R_endDate=2026-12-05&genericResultSet=false` | An array of rows, shown below. |
| `/journalentries?glAccountId=3&toDate=2026-12-05&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=entry_date&sortOrder=DESC` | `{"totalFilteredRecords":1173,"pageItems":[ … ]}`, with one entry in the shape LG4 gives. The report reads `transactionDate`. For a GL account with no entry, `{"totalFilteredRecords":0,"pageItems":[]}`. |
| `/journalentries?glAccountId=3&fromDate=2026-12-05&toDate=2026-12-05&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=id&sortOrder=DESC&runningBalance=true` | The same shape, for the date that the read before gave. The report reads `organizationRunningBalance` and `runningBalanceComputed`. |

A customer, as the list gives it, with the fields R4 and R8 read. A customer with no external id has no `externalId`:

```json
{
  "id": 6, "accountNo": "000000006", "externalId": "C000006",
  "status": { "id": 300, "code": "clientStatusType.active", "value": "Active" },
  "active": true, "activationDate": [2026, 11, 1],
  "legalForm": { "id": 1, "code": "legalFormType.person", "value": "Person" },
  "timeline": { "submittedOnDate": [2026, 11, 1], "activatedOnDate": [2026, 11, 1] }
}
```

An account, as the list gives it, with the fields R4, R9, R12 and R13 read. A closed account has `timeline.closedOnDate` and the `status.code` `savingsAccountStatusType.closed`. An account that never held money has a `summary` with `accountBalance`, `availableBalance`, `totalInterestPosted` and `interestNotPosted`, each zero, and no date:

```json
{
  "id": 7, "accountNo": "000000007", "externalId": "99-0001-0000037-000",
  "savingsProductId": 1, "savingsProductName": "Savings account (NZD)",
  "status": { "id": 300, "code": "savingsAccountStatusType.active", "value": "Active" },
  "timeline": { "submittedOnDate": [2026, 11, 1], "approvedOnDate": [2026, 11, 1], "activatedOnDate": [2026, 11, 1] },
  "currency": { "code": "NZD", "name": "New Zealand Dollar", "decimalPlaces": 2 },
  "summary": {
    "totalDeposits": 5768.280000, "totalWithdrawals": 1114.390000,
    "totalInterestEarned": 6.690000, "totalInterestPosted": 5.290000, "totalWithholdTax": 0.930000,
    "accountBalance": 4658.250000, "availableBalance": 4658.250000,
    "interestNotPosted": 1.400000, "lastInterestCalculationDate": [2026, 12, 5]
  },
  "savingsAmountOnHold": 0.000000
}
```

The rows of Fineract's report, as it answered for the baseline:

```json
[
  { "glcode": "1010-NZD", "name": "Settlement (NZD)", "debit": 2420695.730000, "credit": null },
  { "glcode": "1010-USD", "name": "Settlement (USD)", "debit": 1755827.780000, "credit": null },
  { "glcode": "2010-NZD", "name": "Customer deposits (NZD)", "debit": null, "credit": 2421927.740000 },
  { "glcode": "2010-USD", "name": "Customer deposits (USD)", "debit": null, "credit": 1755910.500000 },
  { "glcode": "2030-NZD", "name": "Withholding tax payable (NZD)", "debit": null, "credit": 261.350000 },
  { "glcode": "2030-USD", "name": "Withholding tax payable (USD)", "debit": null, "credit": 17.510000 },
  { "glcode": "5010-NZD", "name": "Interest expense (NZD)", "debit": 1493.360000, "credit": null },
  { "glcode": "5010-USD", "name": "Interest expense (USD)", "debit": 100.230000, "credit": null }
]
```

An interest posting of nothing, as the search gives it (R10):

```json
{ "id": 1534, "transactionType": { "id": 3, "code": "savingsAccountTransactionType.interestPosting", "value": "Interest posting" },
  "entryType": "CREDIT", "externalId": null, "date": [2026, 12, 1], "submittedOnDate": [2026, 12, 1],
  "amount": 0.000000, "runningBalance": 0.000000, "reversed": false }
```

Refusals the tests use:

| Request | Status | Error code |
|---|---|---|
| `/runreports/{name}` for a name no report has | `404` | `error.msg.resource.not.found`, with the entry `error.msg.report.name.not.found` |
| `/runreports/Trial%20Balance%20Table` without its dates | `400` | `validation.msg.validation.errors.exist`, with one entry `error.msg.report.missing.parameter` for each date |

## Test list

All tests are in `Tooling.Tests`, and are written as LG3's and LG4's are: a handler in place of the network that records every request, a stand-in for Docker, and a `TimeProvider` of the test's own.

The **stand-in for Fineract that holds a bank** (LG3, LG4) learns what this spec needs. It lists its customers in pages, with their legal form, state and `timeline`. It gives each account a `summary` and an amount on hold, worked out from the transactions it holds, and an `interestNotPosted` with its date that a test sets. It answers the search by Fineract's id of an account, in pages that `offset` counts. It keeps a GL: for every deposit, withdrawal, interest posting and withheld tax that it holds, the two journal entries that LG2 and LG3 saw, with the date and the currency of the transaction. For a hold, for a release and for an interest posting of nothing it keeps none. It answers Fineract's report `Trial Balance Table` from those entries, by their dates, and the latest entry of a GL account with a running balance, which is computed when its job `ACC_RBAL` has run since the entry was made. A test may give it a customer, an account, a transaction or a journal entry of its own making, may change one figure it holds, and may make one read end in a refusal or in no response.

The tests may read plans, to know what a report should say (R2). Unless a test says otherwise, the stand-in holds the plans of the default bank from 2026-11-01 to 2026-11-10, each booked and advanced, with interest of the test's own making on some accounts, and the business date 2026-11-11.

### R7, R18, R19 The text of a control report

Logic alone, with no handler: a report is made from figures of the test's own.

- A report with no customer, no account and no transaction has 37 lines: `control-report 2`, the date, the two lines of numbers with the count 0 and the SHA-256 of nothing, `tax-numbers 0`, three lines for each currency (`balances`, `on-hold`, `interest-not-posted`) with zero, sixteen `gl` lines with `0.00`, two `trial-balance` lines, and eight `check` lines that agree.
- The kinds of line come in the order of R18's table, whatever the order in which the figures were given.
- Within a kind the lines are in ordinal order: `customers entity` before `customers person`; `transactions 2026-11-09` before `transactions 2026-11-10`; `interest-as-at NZD 2026-12-01` before `interest-as-at NZD none`; `gl 1010-USD` before `gl 1900-NZD`.
- The same figures given in two orders give the same text.
- Every line ends with a line feed, no line has two spaces together, and none ends with a space.
- An amount of 2,421,927.74 is written `2421927.74`, zero `0.00`, one cent `0.01`, and an amount of minus twelve `-12.00`. An amount read as `261.350000` is written `261.35`.
- An amount of `0.005` in NZD is written `0.005`, and no report is refused for the decimal places of an amount. Two amounts of `0.004` and `0.006` have the sum `0.01`. An amount in a currency the table does not have is refused.
- The SHA-256 of the six corporate account numbers, given in any order, is the figure under the rules, and that of no number is the other.
- A line whose count is zero is left out for `customers`, `accounts`, `transactions`, `reversed`, `sum` and `interest-as-at`, and is there for the lines R18 marks "always".
- A check that differs is written `differs`, and the report then differs.

### R3, R5, R6, R8, R9 Customers and accounts

- **The counts.** The lines of `customers` and `accounts` are what the plans give: three entities and the persons of the ten dates, all active; the accounts by product, currency and state, with the accounts the plans closed as `closed`. The test works the expected lines out from the plans.
- `as-at` is 2026-11-10, the stand-in's close-of-business date.
- **The numbers.** `customer-numbers` and `account-numbers` hold the counts and the SHA-256 of the numbers of the plans. A customer and an account of the test's own making with no external id are counted in `customers` and `accounts` and not in the two lines of numbers.
- A customer with no legal form is counted under `none`. An account that is submitted and not approved is counted under the state Fineract's code gives, `submitted.and.pending.approval`.
- **Pages.** With 450 customers and 450 accounts of the test's own making, the handler saw three pages of each, with the offsets 0, 200 and 400, each with `orderBy=id`, `sortOrder=ASC` and a `limit` of 200.
- A total that changes between two pages is a failure, and the report says that Fineract was written to while it was read.
- The short name of a product comes from `GET /savingsproducts`: with ids of the stand-in's own for the four products, none of them 1 to 4, the lines are the same.
- The handler saw the requests of R5 in the order of R5, and no two were under way at once.

### R10, R11 Transactions

- **The counts.** The lines of `transactions` are what the plans give for each date and kind, with the interest postings and the tax the test made.
- **The sums.** The lines of `sum` are the counts and the sums of the plans' amounts, for each currency and kind.
- The search is sent once for each account, by Fineract's id, with no date. An account with no transaction gets one search and no line.
- **More than one page.** An account with 450 transactions of the test's own making: three searches, with the offsets 0, 1 and 2.
- **A reversed transaction.** A deposit that the stand-in holds as reversed is in a line `reversed`, with its date and kind, and in no line of `transactions` and no `sum`.
- **An interest posting of nothing** is counted in `transactions` and in the count of `sum`, and adds nothing to the amount.
- A kind of the test's own making, `savingsAccountTransactionType.feeDeduction`, is counted and added under `feeDeduction`.
- A transaction's business date is its `date`: one with a later `submittedOnDate` is counted on its `date`.

### R12, R13 Balances, holds and interest

- `balances` gives, for each currency, the number of accounts and the sum of the planned balances with the interest and the tax the test made.
- `on-hold` gives the number of accounts with a hold in place and the sum of those holds, as the plans give them.
- An account whose `summary` has no `totalDeposits` and a balance of zero adds one to the count and nothing to the amount.
- **Interest.** Three accounts in NZD have 0.80 as at 2026-11-08, 1.40 as at 2026-11-10 and 0.25 as at 2026-11-10, and every other account has none: `interest-not-posted NZD 2.45`, `interest-as-at NZD 2026-11-08 1 0.80`, `interest-as-at NZD 2026-11-10 2 1.65`, and a line `none` with the number of the other accounts in NZD and `0.00`.
- The report sent no request that would make Fineract work interest out, and its own figure is the sum of what the stand-in holds, whatever the balances are.

### R14, R15 The trial balance

- **The figures.** Each `gl` line is what the plans and the test's interest give: `1010-<CUR>` the deposits less the withdrawals, `2010-<CUR>` the balances, `5010-<CUR>` the interest, `2030-<CUR>` the tax, and every "Not used" account `0.00` on the side of its type.
- `trial-balance` gives, for each currency, two equal sums.
- The request names the office `1`, the start date `2009-01-01`, the end date `D`, and `genericResultSet=false`.
- A GL account with no row has zero on the side its type gives: debit for `1900-NZD` and `5900-NZD`, credit for `2900-NZD` and `4900-NZD`.
- **Refused.** Each exits with `1`, says why, and writes nothing to standard output: Fineract lists a seventeenth GL account; it lists fifteen, and the report names the one that is missing and `load`; a row names a `glcode` the chart does not have; a row has both figures; a row has neither.
- The latest journal entry is asked for each of the sixteen GL accounts, in the order of LG2 R3's table, NZD first, by the two reads of R15. For a GL account with no entry the second is not sent.

### R16, R17 The checks

- On the stand-in as it is, all eight checks agree, and the verb exits with `0`.
- Each line below is one case, made by changing one thing the stand-in holds. The text is written whole, the checks named differ and no other does, standard error names each with both figures, and the verb exits with `3`.
- The `accountBalance` of one account in NZD is 0.01 higher: `deposits` and `movements` differ for NZD, and nothing differs for USD.
- One account in USD holds a deposit that its balance does not count: `movements` differs for USD.
- `1010-NZD` has one more journal entry, of the test's own making, with no other side, and the job has run since: `trial-balance` differs for NZD, and no other check does.
- The job has not run since the last entry of `2010-USD`: `running-balances` differs for USD, and standard error names `2010-USD`.
- The running balance of `5010-NZD` is 1.00 higher than the figure of Fineract's report: `running-balances` differs for NZD.
- A "Not used" account, `1900-NZD`, has an entry of the test's own making, and the job has not run since: its `gl` line shows the amount, and `trial-balance` and `running-balances` differ for NZD.
- A hold and a release change no check: on an account with a hold in place, `movements` agrees.
- A reversed deposit of the test's own making, which the stand-in holds with the balance and the GL as they were before the deposit, changes no check.

### R1, R2, R4, R20 to R22 `report`

- **A report.** `report` exits with `0`. What it wrote to standard output is the text of the report and nothing else, and standard error is empty.
- **After `open`.** On a stand-in that holds the reference data, the business date 2026-11-01 and nothing else: `as-at 2026-10-31`, and the 37 lines of an empty report.
- **Refused before anything is read.** Fineract has no business date: the verb exits with `1`, names `open`, and sent no request after `GET /businessdate`.
- **Not quiet.** Each exits with `1`, names what it found, says that the report is made after an advance and before the next business date is booked, and writes nothing to standard output: the plan of the open date is booked; a customer was activated on the open date and has no account; an account was submitted on the open date and has no transaction; one hold is dated the open date, and no journal entry is; one journal entry of the test's own making is dated the open date, and no transaction is.
- A transaction dated `D` with a `submittedOnDate` of the open date does not make the report refused.
- **A request fails.** The search of the fortieth account gets no response: the verb exits with `1`, names the request, wrote nothing to standard output, and sent no request after it. The same when Fineract's report is refused with `error.msg.resource.not.found`: the refusal names the report and the error code.
- In every test of this spec's whole list, the handler was sent no request that is not a `GET`, and none with an `Idempotency-Key` (R22).
- After a report the stand-in holds what it held before.
- **The report does not read the plan.** On a stand-in that holds customers, accounts and transactions of the test's own making and no step of any plan, the report gives their counts and sums, and its checks agree (R2).
- With `report extra` the command exits with `2`, the handler was sent no request, and the usage it writes names `report`.
- When the handler fails to connect, `report` exits with `1` and names `start`. When the password store has no `api` password, the same, and no store was made or changed. When Fineract answers `401`, `report` exits with `1`.
- Nothing the command wrote, in any test of this spec, holds the password the client was given.
- In every test of this spec the time did not move: the report waits for nothing.

### R24 Live checks

They run when `MYBANK_LEGACY_TEST_FINERACT` is set, against a Fineract as R24 says. Each uses the real client. None writes.

- The report, made by the code of `report`, is not refused, and each of its eight checks agrees.
- Fineract's report `Trial Balance Table`, asked as R14 says: every row has the four names `glcode`, `name`, `debit` and `credit`, exactly one of the last two is a number, and every `glcode` is one of the chart.
- For each GL account that has a row, the latest journal entry up to the close-of-business date has `runningBalanceComputed` true.
- No account has a `summary.lastInterestCalculationDate` after the close-of-business date.
- When the close-of-business date is 2026-12-05, the last business date of the stretch: the SHA-256 of the report's text is the figure the check holds (R19). The figure is written into the check in the commit that adds it, from the report of a baseline that `rebuild` built, and the lines under the rules are compared with that report then.
- `GET /runreports/No%20Such%20Report` is a refusal with the status `404` and the error code `error.msg.resource.not.found`.
- Without the variable each is reported as skipped, with a reason that names the variable.

### R19, R23, R25

No automated test. R25 is for review.

R19 and R23, and what the tests above cannot show of the verb, are shown by hand, once, and again by the closing demo of the roadmap:

1. `rebuild`. Then `report`, with its output kept in a file outside the repository. It exits with `0`, and the file has 201 lines (200 before MG6), eight of them `check` lines that agree. The time is noted (R23).
2. The file's lines are compared with the lines under the rules. Where they differ, the spec or the code is wrong, and the one that is wrong is corrected.
3. With `MYBANK_LEGACY_TEST_FINERACT` set, the live checks of LG1, LG2, LG4 and LG5 run and pass.
4. `backup` to a folder outside the repository. `rebuild` again, and `report` into a second file. The two files are the same, byte for byte.
5. `book`. `report` exits with `1`, says that Fineract is not quiet, and writes nothing to standard output. `advance 2026-12-06`. `report` exits with `0`, and its second line is `as-at 2026-12-06`.
6. `restore` from the folder of step 4. `report` into a third file: it is the same as the first.
7. The time of step 1 is written into `legacy/README.md`.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. After every commit but a red one, `dotnet test` passes at the root and in `legacy/`.

1. **The text of a control report** (R7, R18, R19): the exact amount, the digest, the kinds of line, their order and their text. Red, then green.
2. **Customers and accounts** (R3, R5, R6, R8, R9): the date the report is as at, the lists and their pages, the counts and the two lines of numbers. The stand-in learns the list of customers here. Red, then green.
3. **Transactions** (R10, R11): the search of every account, the counts by date and kind, the sums by currency and kind, and what is reversed. Red, then green.
4. **Balances, holds and interest** (R12, R13). Red, then green.
5. **The trial balance** (R14, R15): Fineract's report, the sixteen lines, the sums, and the running balances. The stand-in learns its GL here. Red, then green.
6. **The checks** (R16, R17). Red, then green.
7. **`report`** (R1, R2, R4, R20 to R22): the verb, a Fineract that is not quiet, and a report that is refused or fails. LG1 R19 names the verb in the green commit. Red, then green.
8. **The live checks** (R24). Tests and no production code: written, shown to be skipped without the variable, and passed once against a Fineract that `rebuild` built.
9. **Wiring: how to work** (R23, R25). `legacy/README.md`, LG1 R33, and the seven steps shown by hand, with the time seen in step 1.

`Tooling` still declares no package: the base class library has SHA-256 and the decimal.

LG5 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../roadmaps/lg-legacy-bank.md](../roadmaps/lg-legacy-bank.md) | Item LG5: what this spec decides for a quiet Fineract, for interest earned and not yet posted, for the trial balance and for the checks. Section 7, rows 3 and 8, which this spec decides. Item LG6: what LG5 saw. The tracking table, and section 9. |
| With this spec | [../glossary.md](../glossary.md) | The row of "Control report": what it holds, and as at which date. |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| When this spec is accepted | [lg4-advancing-the-business-date.md](lg4-advancing-the-business-date.md) | The table under R2: `TBL_UDET` is never started, because the trial balance is read from Fineract's report `Trial Balance Table`, which needs no job (R14). R10 says that Fineract posts nothing to an account that has earned nothing: on a savings product it posts an amount of zero (see "What this spec takes from Fineract as seen"). No code changes with either. |
| Step 7 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | R19: the verb `report`. |
| Step 9 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | R33: `legacy/README.md` describes twelve verbs. |
| When LG5 lands | [../README.md](../README.md), [../roadmaps/lg-legacy-bank.md](../roadmaps/lg-legacy-bank.md) | "Current work", and the tracking table. |
