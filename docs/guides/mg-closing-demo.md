---
title: The closing demo of MG
status: note
language: en
created: 2027-01-01
updated: 2027-01-03
related:
  - docs/roadmaps/mg-migration.md
  - docs/guides/migration-tool.md
  - docs/guides/local-run.md
  - docs/guides/using-the-bank.md
  - docs/guides/build-and-test.md
  - docs/operator-routes.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/features/mg4-the-extract.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg9-transform-and-package.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
  - docs/features/mg7-the-mock-run-by-one-command.md
  - docs/features/mg8-the-parallel-run.md
---

# The closing demo of MG

How the closing demo of the [MG roadmap](../roadmaps/mg-migration.md) is shown, step by step. The steps are those of the roadmap's section 3, with the same numbers.

It needs the .NET SDK, Docker, `aspire`, `curl` and `jq`, and the legacy bank. **It resets the local bank many times, without a question**: a start with `--reset` does, and so does every mock run that begins at `report`, `extract`, `profile`, `package` or `reset`. What the local bank holds is then gone. **It also replaces the legacy bank**, in steps 3 and 11, and step 10 books a month of business in it.

## The order

| When | What |
|---|---|
| First | [Steps 1 and 2](#steps-1-and-2-the-bank-on-its-new-core), on an empty local bank. The first mock run drops what they made. |
| Then | [Step 3](#step-3-the-bank-that-is-migrated): the legacy bank that is migrated. Half an hour for a rebuild, two minutes for a restore. |
| Then | [Steps 4 to 7](#step-4-the-mock-run), in their order. |
| Then | [Step 9](#step-9-a-migrated-account-goes-on), on the core that step 7 left, which is whole. It closes a business date, so it comes after everything that needs the date of the load. |
| Then | [Step 8](#step-8-a-total-that-does-not-agree), which resets the local bank by itself. |
| Then | [Step 10](#step-10-the-parallel-run), on a mock run of its own. It books in both banks, so the legacy bank is no baseline afterwards. |
| Last | [Step 11](#step-11-again), which puts the legacy bank back and resets the local bank by itself. |
| Before or after | [Step 12](#step-12-the-rest-of-the-bank), which is tests. |

## What every step uses

Run these in `bash`, at the root of the repository, once the local bank is up. The steps after them go on in the same shell:

```sh
operator_secret="$(aspire secret get Parameters:operator-credential-local --apphost src/AppHost | tail -n 1)"
core() { curl -sS -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" "$@"; echo; }
books=http://127.0.0.1:14412/operator/core
runs=~/mybank-mock-runs; mkdir -p "$runs"

# without <file> <text>: takes the lines out of a file that hold a text.
without() { grep -vF "$2" "$1" > "$1.new" && mv "$1.new" "$1"; }

# anew <manifest or control file> <file>...: makes the line of each file anew, in extract.json or in control.json.
anew() {
  local manifest="$1" folder file; folder="$(dirname "$1")"; shift
  for file in "$@"; do
    jq -c --arg name "$file" --argjson bytes "$(wc -c < "$folder/$file")" --arg sha "$(sha256sum < "$folder/$file" | cut -d' ' -f1)" \
      '(.files[] | select(.name == $name)) |= (.bytes = $bytes | .sha256 = $sha)' "$manifest" > "$manifest.new" && mv "$manifest.new" "$manifest"
  done
}
```

The folders of the mock runs and of the parallel run hold the name, the tax number and the balance of every customer. Keep them outside the repository, and delete them when the demo is over.

## Steps 1 and 2: the bank on its new core

**Step 1.** Start the local bank on an empty database, with the new core as its backend and no Fineract:

```sh
dotnet run --project src/AppHost -- --reset --newcore
```

Then go through "The bank on its new core" in [using-the-bank.md](using-the-bank.md), from its beginning to the table of five entries: the chart, the products, a corporate customer with an account in NZD and one in USD, an inward payment, an outward payment, an outward payment that comes back, and a return of an inward payment. The backend balance check agrees after each: `channels:feeds` in `/health` of `bank-worker` is `healthy`, and its `oldestCheckedDateTime` moves on.

**Step 2** is the rest of that section: the month end with the interest and the tax on the feed and on the end-of-day statement, the reversal that reaches the feed as an entry with a return of, and the dormant account whose payment instruction is rejected. That a payment instruction waits for its answer while a date is closing is shown by a test, because a close in fast-forward is too short for a hand to meet it:

```sh
MYBANK_TEST_SQLSERVER="$(tests/test-server/start.sh)" dotnet test tests/Contract.Tests --filter FullyQualifiedName~DateIsClosingTests
```

Leave the AppHost running. Every later step needs it.

## Step 3: the bank that is migrated

Build the migration bank. This removes the legacy bank that is there, and takes about half an hour. Keep a backup of it: a restore takes two minutes.

```sh
dotnet run --project legacy/src/Tooling -- rebuild migration
dotnet run --project legacy/src/Tooling -- backup ~/mybank-backups/migration-baseline
```

Or put it back from a backup of an earlier build:

```sh
dotnet run --project legacy/src/Tooling -- restore ~/mybank-backups/migration-baseline
```

Count the kinds of dirty data, each with the number of records that have it. [`legacy/README.md`](../../legacy/README.md) says what each kind is:

```sh
dotnet run --project legacy/src/Tooling -- dirt 2026-12-05 migration | cut -d' ' -f1 | sort | uniq -c
```

Nine accounts show a balance that Fineract would never give: the two of `below-zero` and the seven of `fraction`. `corrupt`, the last thing that `rebuild migration` does, wrote them into Fineract's database. Fineract goes on with such a bank: step 10 puts the nine balances right through Fineract's API, and then books a month on them.

Write its control report. It takes about two minutes, and a mock run makes its own:

```sh
dotnet run --project legacy/src/Tooling -- report > "$runs/control-report.txt"; echo "exit $?"
grep -E ' differs' "$runs/control-report.txt"
```

It exits with `3`, and not with `0`: the report is made, and its checks `deposits` and `movements` differ, by what `corrupt` wrote.

## Step 4: the mock run

```sh
./mock-run.sh "$runs/first"; echo "exit $?"
```

It carries out eight parts, says after each how long it took, and exits with `0`. Its last lines are those of the reconciliation, and then the run's own:

```
layer counts passes
layer totals passes
layer records passes
layer trial-balance passes
layer accrued-interest passes
core passes
reconciliation passes
part reconcile 0 8
mock-run passes 347
```

What it said is in the log too. The times that were seen are in [migration-tool.md](migration-tool.md), "The mock run":

```sh
grep -E '^(build|part|mock-run) ' "$runs/first/mock-run.log"
```

The package of the migration bank is the one whose name begins `38b389fdbdb73ca6`, on every machine and after every rebuild.

## Step 5: the migration reconciliation

The report has each layer with its two sides, and each figure with what the legacy bank had, what is stated between, and what the core has:

```sh
report="$runs/first/reconciliation.txt"
grep -E '^(layer|compared|core|result)' "$report"
grep -E '^figure (customers|accounts|balances|transit|interest) ' "$report"
grep -A 1 '^figure gl 2020-NZD' "$report"
grep -cE ' differs|^differs' "$report"        # 0: nothing differs
```

The three lines `compared` are the comparisons record by record: the 361 customers, the balance of each of the 425 accounts, and the accrued interest of each. Their last number is how many differ, which is 0.

`figure gl 2020-NZD credit 0 1184.94 1184.94` says that the legacy bank's books held no interest payable, and the line under it that `opening-accrued-interest` states the difference: what each account had earned, and Fineract had not posted. The figures of this bank, and why each is what it is, are in the [MG5 spec](../features/mg5-load-and-the-migration-reconciliation.md), "What a load and a reconciliation of the two banks hold".

The core says of itself that its books agree, by a proof run and by the comparison of interest:

```sh
core $books/proof-runs -d '{"requestId": "demo-proof-1"}' | jq -c '{outcome, books}'
core $books/interest-comparison | jq -c .interest
```

Both say `agree`.

## Step 6: what was cleansed

The data profile says what the legacy bank really holds, and the cleansing report what became of it:

```sh
grep '^findings ' "$runs/first/profile.txt" | grep -v ' 0$'
grep '^rule ' "$runs/first/package/cleansing.txt"
grep '^named CR7 ' "$runs/first/package/cleansing.txt"     # every account whose balance was taken from its transactions
grep '^stated ' "$runs/first/reconciliation.txt"           # what each rule changed of a figure of the reconciliation
```

Each figure of the reconciliation is the control total, changed by its `stated` lines and by nothing else. For the accounts:

```sh
grep -A 4 '^figure accounts 473' "$runs/first/reconciliation.txt"
```

The legacy bank had 473, and the core has 425. The 48 between them are 39 closed accounts that held nothing (`CR1`), three that were closed with interest never posted (`CR2`), four that were closed and still hold money (`CR3`), and two applications that were never approved (`CR4`). Each is named in the cleansing report.

The four of `CR3` hold NZD 15.12 together, which the new core owes on `2040-NZD`. It does not know to whom: their customers, `C000014`, `C000197`, `C000226` and `C000240`, had no other account that came over, so `CR8` left them out. Only the cleansing report and the extract say whose the money is:

```sh
grep '^named CR3 ' "$runs/first/package/cleansing.txt"
```

## Step 7: a package that is not what it was, and a batch that comes twice

Each showing has a folder of its own, with a copy of the package of step 4: a mock run writes over nothing, so it takes no folder that has a reconciliation report.

**A batch that comes twice**, while the core of step 4 stands. The load refuses the batch number, and the run stops at `load` with the exit status `1`:

```sh
mkdir "$runs/twice"; cp -r "$runs/first/package" "$runs/twice/"
./mock-run.sh "$runs/twice" from=load; echo "exit $?"
```

```
transit NZD 1090-NZD 0
transit USD 1090-USD 0
batch 1: batchLoaded. It ended on 2026-12-06: a batch number loads once. As long as that date is not closed, reconcile says whether the package came whole.
part load 1 5
mock-run stopped load 14
```

**One byte that was changed.** The first digit of the first balance. The load names the file, and has written nothing:

```sh
mkdir "$runs/byte"; cp -r "$runs/first/package" "$runs/byte/"
sed -i '1s/"balance":"3/"balance":"4/' "$runs/byte/package/accounts.jsonl"
cmp "$runs/first/package/accounts.jsonl" "$runs/byte/package/accounts.jsonl"
./mock-run.sh "$runs/byte" from=reset; echo "exit $?"
core $books/customers/C000001 | jq -c .
```

```
The package is refused. accounts.jsonl has not the size and the SHA-256 that control.json gives it: it was changed after it was packaged.
part load 1 2
mock-run stopped load 32
```

The core has the reference data and no customer: `C000001` is answered `unknownCustomer`.

**A load that stops.** Press Ctrl+C some seconds after the line `batch begun`, and not before it. Pressed earlier, it stops the part `reset`, and the script says that the hosts may be stopped. Then start the AppHost again, and begin again with `from=reset` and the same folder:

```sh
mkdir "$runs/stopped"; cp -r "$runs/first/package" "$runs/stopped/"
./mock-run.sh "$runs/stopped" from=reset; echo "exit $?"      # Ctrl+C after "batch begun"
./mock-run.sh "$runs/stopped" from=load; echo "exit $?"
cmp "$runs/first/reconciliation.txt" "$runs/stopped/reconciliation.txt" && echo the same
```

The first run ends with `mock-run stopped load`, and with `1`. The second says `batch going-on`, and how much was there already: the second number of each line, which depends on the moment of the Ctrl+C. It loads the rest, nothing is there twice, and the reconciliation report is that of step 4, byte for byte:

```
batch going-on
customers 0 361
tax-data 209 99
accounts 425 0
gl-balances 7 0
batch ended
```

## Step 9: a migrated account goes on

The core is the one that the load of step 7 left, which is whole. Six accounts of it: a savings account with accrued interest, a corporate account, one that came with a hold, and one of each kind of dirty data that a cleansing rule let through and that shows on the account. What shows on a customer comes after them.

```sh
accounts="99-0001-0000213-001 99-0001-0000002-000 99-0001-0000133-000 99-0001-0000088-000 99-0001-0000424-000 99-0001-0000176-000"
read_them() {
  for a in $accounts; do
    { core $books/accounts/$a; core $books/accounts/$a/interest; } |
      jq -sr '.[0] + {interest: .[1].accruedInterest.amount} | [.accountNumber, .productCode, .accountState, .balance.amount, .amountOnHold.amount, .unusedSinceDate, .accountFreeze.blocks // "-", .interest, .takenOn.firstOpenedDate] | join("  ")'
  done
}
read_them
core $books/accounts/99-0001-0000133-000/holds | jq -c '.holds[]'
core $books/accounts/99-0001-0000133-000/lines/0 | jq -c '.lines[] | {lineNumber, side, amount, postingKind, bookingDate, valueDate}'
core $books/accounts/99-0001-0000133-000 | jq -c .takenOn
```

| Account | What it is | Product | Balance | On hold | Unused since | Accrued interest | First opened |
|---|---|---|---|---|---|---|---|
| `99-0001-0000213-001` | A savings account | `SUSD` | 16,342.88 | 0 | 2026-11-23 | 4.09 | 2026-11-11 |
| `99-0001-0000002-000` | A corporate account, with a hold. Fineract paid it no interest, so it brought none. | `CNZD` | 390,609.25 | 9,962.45 | 2026-12-05 | 0 | 2026-11-01 |
| `99-0001-0000133-000` | It keeps the earlier rate (`CR5`), and came with a hold of 2026-12-01 | `SNZD-OLD` | 5,170.42 | 330.85 | 2026-11-30 | 2.59 | 2026-11-01 |
| `99-0001-0000088-000` | Blocked for credits in Fineract, and frozen for all activity here (`CR6`) | `SNZD-OLD` | 3,434.06 | 0 | 2026-11-10 | 1.72 | 2026-11-01 |
| `99-0001-0000424-000` | Fineract showed -344.54. The balance is what its transactions give (`CR7`). | `SNZD-OLD` | 8,508.83 | 0 | 2026-12-04 | 3.76 | 2026-11-01 |
| `99-0001-0000176-000` | Nobody has used it for more than a year | `SNZD-OLD` | 1,216.50 | 0 | 2025-08-16 | 0.61 | 2025-08-16 |

Each has the number that it had in Fineract, and one line, its opening posting: for `99-0001-0000133-000` a credit of 5,170.42 of the kind `opening`, booked on 2026-12-06. Its `takenOn` has the batch, the day as at, the day on which the legacy bank opened it, and the day since which it was unused there.

What a customer brought for the tax office is its tax data. Three of these six are the customers of accounts above:

```sh
for c in C000001 C000004 C000008 C000013 C000128 C000330; do
  core $books/customers/$c/tax-data | jq -r '[.customerNumber, .customerKind, .taxData[0].taxNumber // "-", .treatment, .rate] | join("  ")'
done
```

| Customer | What it is | Tax number | An interest payment of today is taxed by | At |
|---|---|---|---|---|
| `C000001` | The corporate customer of `99-0001-0000002-000`. It brought its number and no chosen rate. | 139708407 | `defaultRate` | 28% |
| `C000004` | Fineract had the number with hyphens, as `97-863-032` (`CR9`) | 97863032 | `chosenRate` | 17.5% |
| `C000008` | The customer of `99-0001-0000088-000`. Fineract had no number (`CR10`, `none`). | None | `noTaxNumber` | 45% |
| `C000013` | The customer of `99-0001-0000133-000`. Fineract had a number that fails the check (`CR10`, `fails`), and it was not brought. | None | `noTaxNumber` | 45% |
| `C000128`, `C000330` | Two customers with one number (`CR11`). Both came, each with the number, and the new core does not say that they are one person. | 134642440, both | `chosenRate` | 17.5% |

The rate of 17.5% is the one that Fineract withheld at. The cleansing report names every customer of the three rules: `grep -E '^named CR(9|10|11) ' "$runs/first/package/cleansing.txt"`.

Now close the business date, by one request:

```sh
core $books/closed-business-dates -d '{"businessDate": "2026-12-06"}'
until core $books/closed-business-dates/2026-12-06 | jq -e '.state == "closed"' > /dev/null; do sleep 2; done
core $books/eod-runs/2026-12-06 | jq -r '.steps[] | "\(.step) \(.counted)"'
read_them
core $books/accounts/99-0001-0000176-000/state-changes/0 | jq -c '.stateChanges[]'
core $books/interest-comparison | jq -c .interest
```

The run of EOD accrued all 425 accounts, and made seven dormant:

```
payInterest 0
accrueInterest 425
adjustInterest 0
makeDormant 7
proveBooks 0
```

Each account goes on from what it brought, by one day of interest at the rate of its product, over 365:

| Account | Brought | The day | Now |
|---|---|---|---|
| `99-0001-0000213-001` | 4.09 | 16,342.88 at 1.825% is 0.817144 | 4.907144 |
| `99-0001-0000002-000` | 0 | 390,609.25 at 1.825% is 19.5304625 | 19.5304625 |
| `99-0001-0000133-000` | 2.59 | 5,170.42 at 3.65% is 0.517042 | 3.107042 |
| `99-0001-0000088-000` | 1.72 | 3,434.06 at 3.65% is 0.343406 | 2.063406 |
| `99-0001-0000424-000` | 3.76 | 8,508.83 at 3.65% is 0.850883 | 4.610883 |
| `99-0001-0000176-000` | 0.61 | 1,216.50 at 3.65% is 0.12165 | 0.73165 |

The last of them is `dormant`, by `eod`, because it was `Unused since 2025-08-16, for 365 business dates.` So are the six others that Fineract held unused for a year: `grep '^found unused-a-year ' "$runs/first/profile.txt"` names all seven. The books agree, and so does the interest.

## Step 8: a total that does not agree

One account is taken out by hand, in three ways. `$money` holds 16,342.88 USD, and `$empty` nothing. Each is the USD account of a customer who has another account:

```sh
money=99-0001-0000213-001
empty=99-0001-0002200-001
```

**(a) An account that holds money, out of an extract.** Its record goes, its transactions go, and the two lines of the manifest are made anew, so that the extract agrees with itself:

```sh
mkdir "$runs/a"; cp -r "$runs/first/extract" "$runs/first/control-report.txt" "$runs/a/"
without "$runs/a/extract/accounts.jsonl" "\"externalId\":\"$money\""
without "$runs/a/extract/transactions.jsonl" "\"account\":\"$money\""
anew "$runs/a/extract/extract.json" accounts.jsonl transactions.jsonl
./mock-run.sh "$runs/a" from=profile; echo "exit $?"
```

The run stops at `package`, and the local bank is as it was. The accounts no longer add up to the extract's own GL: the three figures are what the accounts hold, what `CR3` left out, and the balance of `2010-USD`:

```
stopped accounts-not-gl 2010-USD 2033839.17 0 2050182.05
part package 1 2
mock-run stopped package 15
```

**(b) An account with a balance of zero, out of an extract.** Nothing of the extract gives it away: it still adds up.

```sh
mkdir "$runs/b"; cp -r "$runs/first/extract" "$runs/first/control-report.txt" "$runs/b/"
without "$runs/b/extract/accounts.jsonl" "\"externalId\":\"$empty\""
without "$runs/b/extract/transactions.jsonl" "\"account\":\"$empty\""
anew "$runs/b/extract/extract.json" accounts.jsonl transactions.jsonl
./mock-run.sh "$runs/b" from=profile; echo "exit $?"
grep -E ' differs|^differs| fails' "$runs/b/reconciliation.txt"
```

The package is made and loaded, each migration transit account holds zero, and the run exits with `3`. Only the control totals find the account, because they came by another path:

```
layer counts control-totals core fails 4
numbers accounts 342871f8… 8d5da043… differs
figure accounts 473 -48 424 differs -1
figure accounts-by-currency USD 85 -12 72 differs -1
figure accounts-in-use SUSD USD 70 0 69 differs -1
result fails
```

**(c) The account that holds money, out of a package.** As if it had been lost between the two machines, by someone who also made the control file anew:

```sh
mkdir "$runs/c"; cp -r "$runs/first/package" "$runs/c/"
without "$runs/c/package/accounts.jsonl" "\"accountNumber\":\"$money\""
anew "$runs/c/package/control.json" accounts.jsonl
./mock-run.sh "$runs/c" from=reset; echo "exit $?"
grep -E ' differs|^differs| fails' "$runs/c/reconciliation.txt"
```

The load takes the package on whole and exits with `3`, because a migration transit account is not at zero. The run goes on, and the reconciliation says at which layer and by how much: one account, its balance, and the 4.09 of interest that it had earned. The layer `records` passes, because the core holds what this package says. The run exits with `3`:

```
transit USD 1090-USD -16342.88
part load 3 34
```

```
layer counts control-totals core fails 4
numbers accounts 342871f8… 93a0aef4… differs
figure accounts 473 -48 424 differs -1
figure accounts-by-currency USD 85 -12 72 differs -1
figure accounts-in-use SUSD USD 70 0 69 differs -1
layer totals control-totals core fails 1
figure balances USD 2050182.055 -0.005 2033839.17 differs -16342.88
layer trial-balance control-totals core fails 4
figure deposits USD 2050182.05 0 2033839.17 differs -16342.88
figure transit USD 1090-USD 0 0 -16342.88 differs -16342.88
figure debits USD 2050238.18 106.76 2034002.06 differs -16342.88
figure credits USD 2050238.18 106.76 2034002.06 differs -16342.88
layer accrued-interest package+control-totals core fails 1
figure interest USD 112.01 -1.16 106.76 differs -4.09
result fails
```

## Step 10: the parallel run

It takes about 45 minutes, most of it while Fineract books. It needs both banks as a mock run left them, with nothing booked in either since, so it cannot follow step 9 on the same core. The mock runs of steps 4 to 8 only read the legacy bank, which is still the baseline of step 3. So make one more mock run, and go on from it at once:

```sh
./mock-run.sh "$runs/tenth"; echo "exit $?"
parallel=~/mybank-parallel-runs; mkdir -p "$parallel"
./parallel-run.sh "$runs/tenth" "$parallel/first" 2027-01-04 migration; echo "exit $?"
```

Its six parts write the plan of each date, book and close the thirty dates in Fineract, extract the legacy bank a second time, take from that extract what it did to each account, book and close the same dates in the new core, and compare. What each part does, how long it takes and what to do when one stops is in [migration-tool.md](migration-tool.md), "The parallel run". It exits with `0`, and its last lines are:

```
figure state 416 7 0
figure on-hold 423 0 0
figure interest 198 225 0
figure tax 318 105 0
figure balance 198 225 0
result passes
part compare 0 18
parallel-run passes 2285
```

The three numbers of a figure are the accounts on which it is equal, explained and different. Nothing is different. The report says by which rule the rest is explained:

```sh
grep -E '^(accounts|steps|rule|left-out|core|result) ' "$parallel/first/parallel-run.txt"
```

```
accounts 425 423 2 157
steps 3102 990
rule AD1 2 2 -
rule AD2 0 0 -
rule AD3 6 6 1039.29
rule AD4 63 62 24.86
rule AD5 390 214 0.098358
rule AD6 417 219 0.013848
rule AD7 354 37 0.01
rule AD8 7 7 -
left-out AD1 99-0001-0004011-000 2026-12-20 GEN-20261220-00117
left-out AD1 99-0001-0004038-000 2026-12-06 GEN-20261206-00097
```

Under them are the comparisons of the new core's own books, which all say `agrees`, and `result passes`.

| Rule | What to say of it |
|---|---|
| `AD1` | Two accounts had their history written anew in Fineract: a deposit of 2026-12-20 that is dated 2026-11-28, and a transaction of 2026-12-03 that is undone. The new core has no such days. The two are not compared from there on. |
| `AD2` | No account that was migrated is paid out and closed in these dates. |
| `AD3` | The six corporate accounts. The legacy bank pays them nothing, and the new core paid one of them 1,039.29. |
| `AD4` | 63 accounts of customers with no good tax number, taxed at 45% in the new core and at 17.5% in Fineract. One of them has no tax in either. |
| `AD5` | Fineract goes on paying interest on tax that it withheld before. It is 9.8 cents at most, and is the main difference between the two cores. |
| `AD6` | What is left is rounding: 1.38 cents at most, where 1.5001 is allowed. |
| `AD7` | One cent of tax, on 37 accounts. |
| `AD8` | The seven accounts of step 9 that the first close made dormant. They are paid like any other. |

An account that no rule needed agrees to the cent. A balance has no rule: it differs by exactly what the interest and the tax differ by.

The report is the same when it is made again, from copies of the plans and the legacy figures. Every date is closed, so nothing is booked:

```sh
mkdir "$parallel/again"; cp -r "$parallel/first/plans" "$parallel/first/legacy-figures.jsonl" "$parallel/again/"
./parallel-run.sh "$runs/tenth" "$parallel/again" 2027-01-04 from=forward migration; echo "exit $?"
cmp "$parallel/first/parallel-run.txt" "$parallel/again/parallel-run.txt" && echo the same
```

**The legacy bank is now no baseline**: it holds a month more, and its impossible states are gone. Step 11 begins by putting it back.

## Step 11: again

Build the legacy bank again, or put it back, by the commands of step 3. After step 10 this is not optional. Then make a second mock run, and hold its files to those of the first:

```sh
./mock-run.sh "$runs/second"; echo "exit $?"
for file in control-report.txt profile.txt reconciliation.txt; do cmp "$runs/first/$file" "$runs/second/$file" && echo "$file: the same"; done
for folder in extract package; do diff -r "$runs/first/$folder" "$runs/second/$folder" && echo "$folder: the same"; done
```

Only the two logs differ, by their instants and their times.

Steps 1 to 9 and 11 were gone through by hand on 2027-01-01, with these figures, when MG7 was built. The legacy bank was put back from a backup for that. Step 10 was gone through on the same day, when MG8 was built.

On 2027-01-02 `rebuild migration` built the legacy bank again, in 33 minutes. Its control report and its extract were those of the bank that was built on 2026-12-30, byte for byte. The SHA-256 of the report begins `63b201f3a84edc44`, and that of the extract's manifest `49481a9f93ef8d3d`. Steps 1, 2 and 9, and the control report of step 3, were gone through again on the same day, with these figures.

## Step 12: the rest of the bank

The last run of CI on `master` has passed, with no Fineract. The contract tests pass against both backends, and the architecture test holds the references of the projects and where Fineract's name may stand:

```sh
gh run list --branch master --limit 1
MYBANK_TEST_SQLSERVER="$(tests/test-server/start.sh)" dotnet test tests/Contract.Tests
dotnet test tests/Architecture.Tests
```

What steps 7 and 8 cannot show by hand is in `tests/Migration.Tests`: `LoadAgainTests` stops a load after any of its calls and runs it again, brings a batch twice, and loads one twice at once; `StoppedLoadTests` has what stops a load for good; and `ReconcileTests`, `CountsAndTotalsTests` and `RecordsAndBalancesTests` give the reconciliation a package and a core that differ in each way that a layer can find.

## When it has been shown

The user said on 2027-01-03 that the demo has been shown, and MG closed on that day, by a change of its own to [../README.md](../README.md), "Current work", to the [map of the roadmaps](../roadmaps/README.md) and to the roadmap's tracking table.
