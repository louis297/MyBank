---
title: The closing demo of PE
status: note
language: en
created: 2026-12-29
updated: 2026-12-29
related:
  - docs/roadmaps/pe-products-and-eod.md
  - docs/guides/local-run.md
  - docs/guides/using-the-bank.md
  - docs/operator-routes.md
  - docs/features/pe1-products.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe7-the-dcs-single-customer-view.md
---

# The closing demo of PE

How the closing demo of the [PE roadmap](../roadmaps/pe-products-and-eod.md) is shown, step by step, with the figures that the bank is held to. The fifteen steps are those of the roadmap's section 3, with the same numbers. The figures were worked out from the formulas of the specs, with whole numbers and apart from the bank's code, and none was taken from the bank.

It needs the .NET SDK, Docker, `aspire` and `jq`, and no Fineract. **It resets the local bank twice**, which drops everything that the local bank holds.

## The order

Step 10 needs a bank on the real calendar and at least two real midnights. All the others need one in fast-forward. The two banks share a database and its ports, so one comes after the other:

| When | What |
|---|---|
| Two days before, or earlier | [Step 10, the first half](#two-days-before-step-10-the-first-half): a bank on the real calendar takes business, and `bank-worker` is stopped. It takes some minutes. |
| On the day, first | [Step 10, the second half](#on-the-day-step-10-the-second-half): `bank-worker` is started, and catches up. |
| Then | A reset, and [steps 1 to 8](#step-1-reference-data), 11, 12, 15 and 9 on a bank in fast-forward, in this order. Step 9 comes last, because it moves the date on, and the figures of the others are those of 2029-01-01. Allow an hour. The year of step 8 takes about three minutes of it. |
| Before or after | [Steps 13 and 14](#steps-13-and-14-the-tests), which are tests. |

## What every step uses

Run these once the bank is up, in `bash`, at the root of the repository. The steps after them go on in the same shell, since they use what the ones before them have set:

```sh
operator_secret="$(aspire secret get Parameters:operator-credential-local --apphost src/AppHost | tail -n 1)"
core() { curl -sS -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" "$@"; echo; }
books=http://127.0.0.1:14412/operator/core

# credit or debit <reference> <account> <amount> <currency> [value date]
movement() { core $books/$1 -d "{\"postingReference\": \"OP-$2\", \"accountNumber\": \"$3\", \"amount\": {\"amount\": \"$4\", \"currency\": \"$5\"}, \"glAccountNumber\": \"1010-$5\"${6:+, \"valueDate\": \"$6\"}}"; }
credit() { movement credits "$@"; }
debit() { movement debits "$@"; }

# Closes every business date up to this one by one request, waits until that is done, and says which date is open then.
close_to() {
  core $books/closed-business-dates -d "{\"businessDate\": \"$1\"}"
  until core $books/closed-business-dates/$1 | jq -e '.state == "closed"' > /dev/null; do sleep 2; done
  core $books/business-date | jq -r '"open: \(.businessDate)"'
}
```

The chart and the products of the local bank are made by the requests of [using-the-bank.md](using-the-bank.md): the loop under "The books of the new core", which makes the twelve GL accounts, and the five requests under "The products of the new core, and their rates".

`bank-worker` is stopped and started by itself, while the rest of the bank runs, by the buttons of the resource in the dashboard, or by these:

```sh
aspire resource bank-worker stop --apphost src/AppHost
aspire resource bank-worker start --apphost src/AppHost
```

## Two days before: step 10, the first half

```sh
dotnet run --project src/AppHost -- --reset
```

Set the first business date, today, on the real calendar. Then make the chart and the products, and open a customer with two accounts:

```sh
today="$(TZ=Pacific/Auckland date +%F)"
core $books/first-business-date -d "{\"firstBusinessDate\": \"$today\", \"calendarMode\": \"realCalendar\"}"
# Here: the chart and the products, by using-the-bank.md.
core $books/customers -d '{"requestId": "customer-1", "customerKind": "person", "name": "Aroha Ngata"}'
core $books/accounts -d '{"requestId": "account-1", "customerNumber": "C100001", "productCode": "SNZD"}'
core $books/accounts -d '{"requestId": "account-2", "customerNumber": "C100001", "productCode": "CNZD"}'
credit night-1 99-0001-0500007-000 1000.00 NZD
credit night-2 99-0001-0500015-000 20000.00 NZD
echo "$today"   # write it down
```

Stop `bank-worker`, by the dashboard or by the command above, and leave the rest running. Two midnights in New Zealand have to pass, and one more does no harm. When the machine has to be stopped meanwhile, stop the AppHost too. On the day start it with **no** `--reset`: `bank-worker` then starts with it, and the second half is seen in what it leaves.

## On the day: step 10, the second half

Before `bank-worker` runs again, the business date is the one of two days ago, and it is due. So the core takes no business:

```sh
core $books/business-date | jq '{businessDate, takingBusiness, due, daysBehind}'
credit night-3 99-0001-0500007-000 1.00 NZD   # 503: try again later
```

Start `bank-worker`, and send the same credit until it is taken:

```sh
aspire resource bank-worker start --apphost src/AppHost
until credit night-3 99-0001-0500007-000 1.00 NZD | tee /dev/stderr | grep -q '[pP]osted"'; do sleep 0.2; done
```

Then read what the catch-up did, with the date that was written down as `first`:

```sh
first=2026-12-29   # the first business date of this bank
last="$(TZ=Pacific/Auckland date -d yesterday +%F)"
for ((day = 0; ; day++)); do
  date="$(date -d "$first + $day days" +%F)"
  core $books/eod-runs/$date | jq -c '[.businessDate, .run, .closingSinceDateTime, (.steps | map("\(.step) \(.counted)") | join(", "))]'
  [ "$date" = "$last" ] && break
done
for account in 99-0001-0500007-000 99-0001-0500015-000; do
  core $books/accounts/$account/accruals/$first | jq -r '.accruals[] | "\(.businessDate) \(.balance.amount) \(.amount.amount)"'
done
```

It holds when:

- every date from the first to yesterday has a run of its own that `ended`, one after the other by their times, with five steps, of which `accrueInterest` counted 2;
- the first account has one accrual of `0.10000000` for each of them, and the second one of `1.00000000`;
- the credit was answered `503` until the last of them had closed, and its booking date is today;
- `core $books/proof-runs/0` has one proof run for each date, and each says `agree`.

When a first of a month was among the dates, its `payInterest` counted 2, and from that day on the accruals are by the balances with the interest in them.

## Step 1: reference data

Stop the AppHost, and start it again with `--reset`. The first business date is **2027-11-01**, so that the year of step 8, 2028, holds a 29 February:

```sh
core $books/first-business-date -d '{"firstBusinessDate": "2027-11-01", "calendarMode": "fastForward"}'
```

Make the chart and the five products, by [using-the-bank.md](using-the-bank.md). Four have the codes and the names of the legacy bank's products, and `TNZD` has three tiers. A product whose GL accounts are not all of its own currency is refused, `interestGlAccount`, with `"found": "wrongCurrency"`:

```sh
core $books/products -d '{"productCode": "XNZD", "name": "Of two currencies", "currency": "NZD", "glAccountNumber": "2010-NZD", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-USD", "interestPayableGlAccountNumber": "2020-NZD", "taxPayableGlAccountNumber": "2030-NZD", "dayCount": "actual365",
  "tiers": [{"fromAmount": {"amount": "0.00", "currency": "NZD"}, "annualRate": "3.65"}]}'
core $books/products | jq -r '.products[] | "\(.productCode) \(.name)"'
```

## Step 2: customers, tax data and accounts

```sh
customer() { core $books/customers -d "{\"requestId\": \"customer-$1\", \"customerKind\": \"$2\", \"name\": \"$3\"}"; }
customer 1 person "Aroha Ngata"
customer 2 person "Hana Moana"
customer 3 organisation "Kowhai Community Trust"
customer 4 organisation "Kauri Timber Limited"

# The first chose 17.5%. The second gave no IRD number, and so nothing is set. The third is exempt. The fourth chose no rate.
core $books/customers/C100001/tax-data -d '{"requestId": "tax-0", "holdsFromDate": "2027-11-01", "taxNumber": "49091850", "chosenRate": "20", "exempt": false}'
core $books/customers/C100001/tax-data -d '{"requestId": "tax-1", "holdsFromDate": "2027-11-01", "taxNumber": "49091850", "chosenRate": "17.5", "exempt": false}'
core $books/customers/C100003/tax-data -d '{"requestId": "tax-3", "holdsFromDate": "2027-11-01", "taxNumber": "35901981", "exempt": true}'
core $books/customers/C100004/tax-data -d '{"requestId": "tax-4", "holdsFromDate": "2027-11-01", "taxNumber": "10000009", "exempt": false}'
```

The first request for tax data is refused, `taxDataNotAllowed`, with `rateNotOffered`: RWT has no rate of 20%. The others are answered `set`. Now the accounts:

```sh
account() { core $books/accounts -d "{\"requestId\": \"account-$1\", \"customerNumber\": \"$2\", \"productCode\": \"$3\"}"; }
account 1 C100001 SNZD; account 2 C100001 SUSD; account 3 C100001 SNZD
account 4 C100002 TNZD; account 5 C100002 SNZD
account 6 C100003 SNZD
account 7 C100004 CNZD; account 8 C100004 CUSD

core $books/accounts -d '{"requestId": "account-9", "customerNumber": "C100001"}'   # 400: an account has a product

aroha=99-0001-0500007-000;     aroha_usd=99-0001-0500015-000; aroha_closing=99-0001-0500023-000
hana_tiers=99-0001-0500031-000; hana_unused=99-0001-0500058-000
kowhai=99-0001-0500066-000
kauri=99-0001-0500074-000;     kauri_usd=99-0001-0500082-000
all="$aroha $aroha_usd $aroha_closing $hana_tiers $hana_unused $kowhai $kauri $kauri_usd"
```

The new core issues these numbers in this order on every new bank, so check them against the answers.

| In this guide | Customer | Taxed at | Product | Credited on 2027-11-01 | What happens to it later |
|---|---|---|---|---|---|
| `aroha` | `C100001` Aroha Ngata | 17.5% | `SNZD` | 1,940.71 | Movements in November (step 4), a credit that counts from an earlier day (step 6) |
| `aroha_usd` | | 17.5% | `SUSD` | USD 1,000.00 | Nothing |
| `aroha_closing` | | 17.5% | `SNZD` | 500.00 | It is closed (step 7) |
| `hana_tiers` | `C100002` Hana Moana | 45% | `TNZD` | 9,000.00 | It crosses the edge of a tier (step 5) |
| `hana_unused` | | 45% | `SNZD` | 1,000.00 | Nobody uses it, and it becomes dormant (step 11) |
| `kowhai` | `C100003` Kowhai Community Trust | Nothing, exempt | `SNZD` | 2,500.00 and 500.00 | A debit that counts from an earlier day, and a reversal (step 6) |
| `kauri` | `C100004` Kauri Timber Limited | 28% | `CNZD` | 120,000.00 | Nothing |
| `kauri_usd` | | 28% | `CUSD` | USD 10,000.00 | Nothing |

## Step 3: one business date

```sh
credit 1 $aroha 1940.71 NZD; credit 2 $aroha_usd 1000.00 USD; credit 3 $aroha_closing 500.00 NZD
credit 4 $hana_tiers 9000.00 NZD; credit 5 $hana_unused 1000.00 NZD
credit 6 $kowhai 2500.00 NZD; credit 7 $kowhai 500.00 NZD
credit 8 $kauri 120000.00 NZD; credit 9 $kauri_usd 10000.00 USD

close_to 2027-11-01
core $books/eod-runs/2027-11-01 | jq -r '.steps[] | "\(.step) \(.begunDateTime) \(.endedDateTime) \(.counted)"'
for a in $all; do
  echo "$a $(core $books/accounts/$a/accruals/2027-11-01 | jq -r '.accruals[0] | "\(.balance.amount) \(.amount.amount)"') $(core $books/accounts/$a | jq -r .balance.amount)"
done
```

The run has five steps in order: `payInterest` counted 0, `accrueInterest` 8, `adjustInterest` 0, `makeDormant` 0 and `proveBooks` 0. Each account has an accrual, and its balance is what it was credited with. A day's interest is the balance times the annual rate, divided by 36,500:

| Account | Balance | Annual rate | The interest of 2027-11-01 |
|---|---:|---|---:|
| `aroha` | 1,940.71 | 3.65% | 0.19407100 |
| `aroha_usd` | USD 1,000.00 | 1.825% | 0.05000000 |
| `aroha_closing` | 500.00 | 3.65% | 0.05000000 |
| `hana_tiers` | 9,000.00 | 1.825% | 0.45000000 |
| `hana_unused` | 1,000.00 | 3.65% | 0.10000000 |
| `kowhai` | 3,000.00 | 3.65% | 0.30000000 |
| `kauri` | 120,000.00 | 1.825% | 6.00000000 |
| `kauri_usd` | USD 10,000.00 | 0.73% | 0.20000000 |

## Step 4: the first interest payment

The account of Aroha Ngata has the movements of "The interest of one account, by hand" in [using-the-bank.md](using-the-bank.md), a year later:

```sh
close_to 2027-11-09; debit 10 $aroha 808.55 NZD
close_to 2027-11-21; credit 11 $aroha 1504.60 NZD
close_to 2027-11-24; debit 12 $aroha 305.84 NZD
close_to 2027-12-01

for a in $all; do
  core $books/accounts/$a/interest-payments/0 | jq -r --arg a $a '.interestPayments[] | "| \($a) | \(.businessDate) | \(.accruedInterest.amount) | \(.amount.amount) | \(.tax.amount.amount) | \(.tax.treatment) |"'
  core $books/accounts/$a | jq -r '"balance \(.balance.amount)"'
done
```

| Account | Paid on | Accrued interest | Interest | Tax | `treatment` | Balance after |
|---|---|---:|---:|---:|---|---:|
| 99-0001-0500007-000 | 2027-12-01 | 5.29481100 | 5.29 | 0.93 | `chosenRate` | 2,335.28 |
| 99-0001-0500015-000 | 2027-12-01 | 1.50000000 | 1.50 | 0.26 | `chosenRate` | 1,001.24 |
| 99-0001-0500023-000 | 2027-12-01 | 1.50000000 | 1.50 | 0.26 | `chosenRate` | 501.24 |
| 99-0001-0500031-000 | 2027-12-01 | 13.50000000 | 13.50 | 6.08 | `noTaxNumber` | 9,007.42 |
| 99-0001-0500058-000 | 2027-12-01 | 3.00000000 | 3.00 | 1.35 | `noTaxNumber` | 1,001.65 |
| 99-0001-0500066-000 | 2027-12-01 | 9.00000000 | 9.00 | 0.00 | `exempt` | 3,009.00 |
| 99-0001-0500074-000 | 2027-12-01 | 180.00000000 | 180.00 | 50.40 | `defaultRate` | 120,129.60 |
| 99-0001-0500082-000 | 2027-12-01 | 6.00000000 | 6.00 | 1.68 | `defaultRate` | 10,004.32 |

Eight payments, each with an entry of the kind `interest`, and each but that of the exempt customer with a second one of the kind `tax`: `core $books/accounts/$aroha/lines/0`. The two on the corporate products are paid and taxed as the others are. The 0.00481100 that rounding leaves of the first is dropped, and each account starts again from zero: its accrued interest is now the accrual of 2027-12-01 alone, `core $books/accounts/$aroha/interest`.

## Step 5: a rate that changes, and a tier

With the business date at 2027-12-02, `SNZD` pays 4.38 from 2027-12-10 on. A change from the business date or from a day before it is refused, `notAfterBusinessDate`:

```sh
rates() { core $books/products/SNZD/rate-sets -d "{\"requestId\": \"rates-$1\", \"holdsFromDate\": \"$2\", \"tiers\": [{\"fromAmount\": {\"amount\": \"0.00\", \"currency\": \"NZD\"}, \"annualRate\": \"4.38\"}]}"; }
rates 0 2027-11-15
rates 1 2027-12-10

close_to 2027-12-05; credit 20 $hana_tiers 2500.00 NZD
close_to 2027-12-14
for a in $aroha $hana_tiers; do core $books/accounts/$a/accruals/2027-12-01 | jq -r '.accruals[] | "\(.businessDate) \(.balance.amount) \(.rateSetNumber) \(.amount.amount)"'; done
```

| Account | Business dates | Days | Balance | Rate set | A day's interest |
|---|---|---:|---:|---|---:|
| `aroha` | 2027-12-01 to 2027-12-09 | 9 | 2,335.28 | 1 | 0.23352800 |
| `aroha` | 2027-12-10 to 2027-12-14 | 5 | 2,335.28 | 2 | 0.28023360 |
| `hana_tiers` | 2027-12-01 to 2027-12-05 | 5 | 9,007.42 | 1 | 0.45037100 |
| `hana_tiers` | 2027-12-06 to 2027-12-14 | 9 | 11,507.42 | 1 | 0.65074200 |

The balance of the second account is in one tier up to 2027-12-05. From 2027-12-06 on it is in two: 10,000.00 at 1.825% is 0.50000000 a day, and 1,507.42 at 3.65% is 0.15074200.

## Step 6: a back-dated posting

On 2027-12-15 Aroha Ngata's account is credited 1,000.00 that count from 2027-11-10, before the interest payment of 2027-12-01, and that of Kowhai Community Trust is debited 1,000.00 that count from 2027-11-20. On the day after, the second credit of the trust, of 500.00 on 2027-11-01, is reversed:

```sh
credit 30 $aroha 1000.00 NZD 2027-11-10
debit 31 $kowhai 1000.00 NZD 2027-11-20
close_to 2027-12-15

posting="$(core $books/accounts/$kowhai/lines/0 | jq -r '.lines[1].postingId')"   # the second line: the credit of 500.00
core $books/reversals -d "{\"postingReference\": \"OP-32\", \"reversesPostingId\": \"$posting\", \"narrative\": \"Credited in error\"}"
close_to 2027-12-16

for a in $aroha $kowhai; do
  core $books/accounts/$a/interest-adjustments/2027-11-01 | jq -r --arg a $a '.interestAdjustments[] | "\($a) \(.businessDate) from \(.firstValueDate): \(.amount.amount)"'
  core $books/accounts/$a/interest | jq -r .accruedInterest.amount
  core $books/accounts/$a/interest-payments/0 | jq -r '.interestPayments[] | "\(.businessDate) \(.amount.amount)"'
done
core $books/accounts/$aroha/interest-adjustments/2027-12-15/days/2027-11-10 | jq -r '.days[] | "\(.date) \(.balanceBefore.amount) \(.balanceAfter.amount) \(.amount.amount)"'
```

**The credit of 1,000.00 to `aroha`, booked on 2027-12-15.** The interest adjustment is 3.60000000:

| Days | Number | Balance as it was | Balance as it is | Interest as it was | Interest as it is | Each day changes by |
|---|---:|---:|---:|---:|---:|---:|
| 2027-11-10 to 2027-11-21 | 12 | 1,132.16 | 2,132.16 | 0.11321600 | 0.21321600 | 0.10000000 |
| 2027-11-22 to 2027-11-24 | 3 | 2,636.76 | 3,636.76 | 0.26367600 | 0.36367600 | 0.10000000 |
| 2027-11-25 to 2027-11-30 | 6 | 2,330.92 | 3,330.92 | 0.23309200 | 0.33309200 | 0.10000000 |
| 2027-12-01 to 2027-12-09 | 9 | 2,335.28 | 3,335.28 | 0.23352800 | 0.33352800 | 0.10000000 |
| 2027-12-10 to 2027-12-14 | 5 | 2,335.28 | 3,335.28 | 0.28023360 | 0.40023360 | 0.12000000 |

**The debit of 1,000.00 from `kowhai`, booked on 2027-12-15.** The interest adjustment is −2.60000000:

| Days | Number | Balance as it was | Balance as it is | Interest as it was | Interest as it is | Each day changes by |
|---|---:|---:|---:|---:|---:|---:|
| 2027-11-20 to 2027-11-30 | 11 | 3,000.00 | 2,000.00 | 0.30000000 | 0.20000000 | −0.10000000 |
| 2027-12-01 to 2027-12-09 | 9 | 3,009.00 | 2,009.00 | 0.30090000 | 0.20090000 | −0.10000000 |
| 2027-12-10 to 2027-12-14 | 5 | 3,009.00 | 2,009.00 | 0.36108000 | 0.24108000 | −0.12000000 |

**The reversal of the 500.00 of `kowhai`, booked on 2027-12-16.** The interest adjustment is −2.31000000:

| Days | Number | Balance as it was | Balance as it is | Interest as it was | Interest as it is | Each day changes by |
|---|---:|---:|---:|---:|---:|---:|
| 2027-11-01 to 2027-11-19 | 19 | 3,000.00 | 2,500.00 | 0.30000000 | 0.25000000 | −0.05000000 |
| 2027-11-20 to 2027-11-30 | 11 | 2,000.00 | 1,500.00 | 0.20000000 | 0.15000000 | −0.05000000 |
| 2027-12-01 to 2027-12-09 | 9 | 2,009.00 | 1,509.00 | 0.20090000 | 0.15090000 | −0.05000000 |
| 2027-12-10 to 2027-12-15 | 6 | 2,009.00 | 1,509.00 | 0.24108000 | 0.18108000 | −0.06000000 |

What each has accrued after the close of 2027-12-16:

| Account | Accruals of 2027-12-01 to 2027-12-16 | Interest adjustments | Accrued interest |
|---|---:|---:|---:|
| `aroha` | 4.30338720 | 3.60000000 | 7.90338720 |
| `kowhai` | 4.93566000 | −4.91000000 | 0.02566000 |

The payment of 2027-12-01 stays as it was for both, and no accrual changes. The difference is paid, or taken, with the payment of 2028-01-01, which is in the table of step 8.

## Step 7: an account that closes

```sh
close_to 2027-12-19
state() { core $books/account-state-changes -d "{\"requestId\": \"$1\", \"accountNumber\": \"$2\", \"accountState\": \"$3\", \"reason\": \"$4\"}"; }
state close-1 $aroha_closing closed "Closed at the request of the customer"      # refused: accruedInterest
core $books/interest-payments -d "{\"accountNumber\": \"$aroha_closing\"}"
debit 40 $aroha_closing 502.11 NZD
state close-1 $aroha_closing closed "Closed at the request of the customer"      # changed
close_to 2027-12-31
core $books/accounts/$aroha_closing/accruals/2027-12-15 | jq -r '.accruals[].businessDate'
core $books/accounts/$aroha_closing/lines/0 | jq '.lines | length'
```

The first request is refused, `accruedInterest`, with 1.05260400. By hand: 9 days at 0.05012400 and 10 at 0.06014880, by the balance of 501.24. The payment off the cycle is 1.05, of which 0.18 is withheld, so the account holds 502.11. That is paid out, and the account is closed.

Its last accrual is that of 2027-12-19, the day before it was closed. All its lines are still read, and there are six: the credit, an interest payment with its tax twice, and the debit.

## Step 8: a year

One request closes the 366 business dates of 2028, with 29 February among them:

```sh
time close_to 2028-12-31
```

Every interest payment and every tax of the accounts, from the first to the last, is in the table below. This holds the bank to it, line by line, and says `the same` when no figure differs:

```sh
for a in $all; do
  core $books/accounts/$a/interest-payments/0 | jq -r --arg a $a '.interestPayments[] | "| \($a) | \(.businessDate) | \(.accruedInterest.amount) | \(.amount.amount) | \(.tax.amount.amount) |"'
done > /tmp/pe-demo-bank.txt
sed -n '/^### The year, by hand/,/^### The tax reports, by hand/p' docs/guides/pe-closing-demo.md | grep '^| 99-' | diff - /tmp/pe-demo-bank.txt && echo "the same"
```

### The year, by hand

Each day earns by the balance that the account has at its close, as in step 3, and a day of a leap year counts as 1 of 365 too. The interest of a day is rounded to eight decimal places. On the first of a month the sum of the days since the last payment is rounded to the cent and paid, and the tax, the payment times the rate of the customer, is rounded to the cent and taken off. The balance then earns from that same day on. The payments of 2028-01-01 to `aroha` and `kowhai` hold the interest adjustments of step 6.

`aroha`, NZD:

| Account | Paid on | Accrued interest | Interest | Tax |
|---|---|---:|---:|---:|
| 99-0001-0500007-000 | 2027-12-01 | 5.29481100 | 5.29 | 0.93 |
| 99-0001-0500007-000 | 2028-01-01 | 13.90689120 | 13.91 | 2.43 |
| 99-0001-0500007-000 | 2028-02-01 | 12.44994720 | 12.45 | 2.18 |
| 99-0001-0500007-000 | 2028-03-01 | 11.68246440 | 11.68 | 2.04 |
| 99-0001-0500007-000 | 2028-04-01 | 12.52401240 | 12.52 | 2.19 |
| 99-0001-0500007-000 | 2028-05-01 | 12.15720000 | 12.16 | 2.13 |
| 99-0001-0500007-000 | 2028-06-01 | 12.59975160 | 12.60 | 2.21 |
| 99-0001-0500007-000 | 2028-07-01 | 12.23071200 | 12.23 | 2.14 |
| 99-0001-0500007-000 | 2028-08-01 | 12.67593720 | 12.68 | 2.22 |
| 99-0001-0500007-000 | 2028-09-01 | 12.71484840 | 12.71 | 2.22 |
| 99-0001-0500007-000 | 2028-10-01 | 12.34245600 | 12.34 | 2.16 |
| 99-0001-0500007-000 | 2028-11-01 | 12.79174080 | 12.79 | 2.24 |
| 99-0001-0500007-000 | 2028-12-01 | 12.41708400 | 12.42 | 2.17 |

`aroha_usd`, USD:

| Account | Paid on | Accrued interest | Interest | Tax |
|---|---|---:|---:|---:|
| 99-0001-0500015-000 | 2027-12-01 | 1.50000000 | 1.50 | 0.26 |
| 99-0001-0500015-000 | 2028-01-01 | 1.55192200 | 1.55 | 0.27 |
| 99-0001-0500015-000 | 2028-02-01 | 1.55390600 | 1.55 | 0.27 |
| 99-0001-0500015-000 | 2028-03-01 | 1.45551000 | 1.46 | 0.26 |
| 99-0001-0500015-000 | 2028-04-01 | 1.55775000 | 1.56 | 0.27 |
| 99-0001-0500015-000 | 2028-05-01 | 1.50943500 | 1.51 | 0.26 |
| 99-0001-0500015-000 | 2028-06-01 | 1.56168700 | 1.56 | 0.27 |
| 99-0001-0500015-000 | 2028-07-01 | 1.51324500 | 1.51 | 0.26 |
| 99-0001-0500015-000 | 2028-08-01 | 1.56562400 | 1.57 | 0.27 |
| 99-0001-0500015-000 | 2028-09-01 | 1.56763900 | 1.57 | 0.27 |
| 99-0001-0500015-000 | 2028-10-01 | 1.51902000 | 1.52 | 0.27 |
| 99-0001-0500015-000 | 2028-11-01 | 1.57159150 | 1.57 | 0.27 |
| 99-0001-0500015-000 | 2028-12-01 | 1.52284500 | 1.52 | 0.27 |

`aroha_closing`, NZD:

| Account | Paid on | Accrued interest | Interest | Tax |
|---|---|---:|---:|---:|
| 99-0001-0500023-000 | 2027-12-01 | 1.50000000 | 1.50 | 0.26 |
| 99-0001-0500023-000 | 2027-12-20 | 1.05260400 | 1.05 | 0.18 |

`hana_tiers`, NZD:

| Account | Paid on | Accrued interest | Interest | Tax |
|---|---|---:|---:|---:|
| 99-0001-0500031-000 | 2027-12-01 | 13.50000000 | 13.50 | 6.08 |
| 99-0001-0500031-000 | 2028-01-01 | 19.17114700 | 19.17 | 8.63 |
| 99-0001-0500031-000 | 2028-02-01 | 20.20567600 | 20.21 | 9.09 |
| 99-0001-0500031-000 | 2028-03-01 | 18.93433200 | 18.93 | 8.52 |
| 99-0001-0500031-000 | 2028-04-01 | 20.27241900 | 20.27 | 9.12 |
| 99-0001-0500031-000 | 2028-05-01 | 19.65192000 | 19.65 | 8.84 |
| 99-0001-0500031-000 | 2028-06-01 | 20.34049500 | 20.34 | 9.15 |
| 99-0001-0500031-000 | 2028-07-01 | 19.71792000 | 19.72 | 8.87 |
| 99-0001-0500031-000 | 2028-08-01 | 20.40881900 | 20.41 | 9.18 |
| 99-0001-0500031-000 | 2028-09-01 | 20.44363200 | 20.44 | 9.20 |
| 99-0001-0500031-000 | 2028-10-01 | 19.81788000 | 19.82 | 8.92 |
| 99-0001-0500031-000 | 2028-11-01 | 20.51226600 | 20.51 | 9.23 |
| 99-0001-0500031-000 | 2028-12-01 | 19.88442000 | 19.88 | 8.95 |

`hana_unused`, NZD:

| Account | Paid on | Accrued interest | Interest | Tax |
|---|---|---:|---:|---:|
| 99-0001-0500058-000 | 2027-12-01 | 3.00000000 | 3.00 | 1.35 |
| 99-0001-0500058-000 | 2028-01-01 | 3.54584100 | 3.55 | 1.60 |
| 99-0001-0500058-000 | 2028-02-01 | 3.73339200 | 3.73 | 1.68 |
| 99-0001-0500058-000 | 2028-03-01 | 3.49966200 | 3.50 | 1.58 |
| 99-0001-0500058-000 | 2028-04-01 | 3.74816040 | 3.75 | 1.69 |
| 99-0001-0500058-000 | 2028-05-01 | 3.63466800 | 3.63 | 1.63 |
| 99-0001-0500058-000 | 2028-06-01 | 3.76326360 | 3.76 | 1.69 |
| 99-0001-0500058-000 | 2028-07-01 | 3.64932000 | 3.65 | 1.64 |
| 99-0001-0500058-000 | 2028-08-01 | 3.77844120 | 3.78 | 1.70 |
| 99-0001-0500058-000 | 2028-09-01 | 3.78617880 | 3.79 | 1.71 |
| 99-0001-0500058-000 | 2028-10-01 | 3.67153200 | 3.67 | 1.65 |
| 99-0001-0500058-000 | 2028-11-01 | 3.80143080 | 3.80 | 1.71 |
| 99-0001-0500058-000 | 2028-12-01 | 3.68632800 | 3.69 | 1.66 |

`kowhai`, NZD:

| Account | Paid on | Accrued interest | Interest | Tax |
|---|---|---:|---:|---:|
| 99-0001-0500066-000 | 2027-12-01 | 9.00000000 | 9.00 | 0.00 |
| 99-0001-0500066-000 | 2028-01-01 | 2.74186000 | 2.74 | 0.00 |
| 99-0001-0500066-000 | 2028-02-01 | 5.62367280 | 5.62 | 0.00 |
| 99-0001-0500066-000 | 2028-03-01 | 5.28041280 | 5.28 | 0.00 |
| 99-0001-0500066-000 | 2028-04-01 | 5.66422080 | 5.66 | 0.00 |
| 99-0001-0500066-000 | 2028-05-01 | 5.50188000 | 5.50 | 0.00 |
| 99-0001-0500066-000 | 2028-06-01 | 5.70573600 | 5.71 | 0.00 |
| 99-0001-0500066-000 | 2028-07-01 | 5.54223600 | 5.54 | 0.00 |
| 99-0001-0500066-000 | 2028-08-01 | 5.74758600 | 5.75 | 0.00 |
| 99-0001-0500066-000 | 2028-09-01 | 5.76897600 | 5.77 | 0.00 |
| 99-0001-0500066-000 | 2028-10-01 | 5.60365200 | 5.60 | 0.00 |
| 99-0001-0500066-000 | 2028-11-01 | 5.81127240 | 5.81 | 0.00 |
| 99-0001-0500066-000 | 2028-12-01 | 5.64472800 | 5.64 | 0.00 |

`kauri`, NZD:

| Account | Paid on | Accrued interest | Interest | Tax |
|---|---|---:|---:|---:|
| 99-0001-0500074-000 | 2027-12-01 | 180.00000000 | 180.00 | 50.40 |
| 99-0001-0500074-000 | 2028-01-01 | 186.20088000 | 186.20 | 52.14 |
| 99-0001-0500074-000 | 2028-02-01 | 186.40867300 | 186.41 | 52.19 |
| 99-0001-0500074-000 | 2028-03-01 | 174.57692600 | 174.58 | 48.88 |
| 99-0001-0500074-000 | 2028-04-01 | 186.81154900 | 186.81 | 52.31 |
| 99-0001-0500074-000 | 2028-05-01 | 180.98712000 | 180.99 | 50.68 |
| 99-0001-0500074-000 | 2028-06-01 | 187.22200450 | 187.22 | 52.42 |
| 99-0001-0500074-000 | 2028-07-01 | 181.38478500 | 181.38 | 50.79 |
| 99-0001-0500074-000 | 2028-08-01 | 187.63335900 | 187.63 | 52.54 |
| 99-0001-0500074-000 | 2028-09-01 | 187.84274850 | 187.84 | 52.60 |
| 99-0001-0500074-000 | 2028-10-01 | 181.98616500 | 181.99 | 50.96 |
| 99-0001-0500074-000 | 2028-11-01 | 188.25546700 | 188.26 | 52.71 |
| 99-0001-0500074-000 | 2028-12-01 | 182.38603500 | 182.39 | 51.07 |

`kauri_usd`, USD:

| Account | Paid on | Accrued interest | Interest | Tax |
|---|---|---:|---:|---:|
| 99-0001-0500082-000 | 2027-12-01 | 6.00000000 | 6.00 | 1.68 |
| 99-0001-0500082-000 | 2028-01-01 | 6.20267840 | 6.20 | 1.74 |
| 99-0001-0500082-000 | 2028-02-01 | 6.20544360 | 6.21 | 1.74 |
| 99-0001-0500082-000 | 2028-03-01 | 5.80768500 | 5.81 | 1.63 |
| 99-0001-0500082-000 | 2028-04-01 | 6.21080660 | 6.21 | 1.74 |
| 99-0001-0500082-000 | 2028-05-01 | 6.01314000 | 6.01 | 1.68 |
| 99-0001-0500082-000 | 2028-06-01 | 6.21626260 | 6.22 | 1.74 |
| 99-0001-0500082-000 | 2028-07-01 | 6.01842600 | 6.02 | 1.69 |
| 99-0001-0500082-000 | 2028-08-01 | 6.22172480 | 6.22 | 1.74 |
| 99-0001-0500082-000 | 2028-09-01 | 6.22450240 | 6.22 | 1.74 |
| 99-0001-0500082-000 | 2028-10-01 | 6.02640000 | 6.03 | 1.69 |
| 99-0001-0500082-000 | 2028-11-01 | 6.22997080 | 6.23 | 1.74 |
| 99-0001-0500082-000 | 2028-12-01 | 6.03169800 | 6.03 | 1.69 |

One month of it, day by day. The account of Aroha Ngata after the payment of 2028-02-01:

- It holds 3,357.03 from 2028-02-01 to 2028-02-29, which are 29 days.
- A day earns 3,357.03 × 4.38 ÷ 36,500 = 0.40284360.
- 29 × 0.40284360 = 11.68246440, which is the accrued interest of 2028-03-01. It rounds to 11.68.
- The tax is 17.5% of 11.68, which is 2.04400 and rounds to 2.04. The account then holds 3,366.67.

### The tax reports, by hand

```sh
for period in NZD/2028-01/2028-01 USD/2028-01/2028-01 NZD/2028-01/2028-12 USD/2028-01/2028-12; do
  core $books/tax-reports/$period | jq -r '"\(.currency) \(.firstDate) \(.lastDate) \(.interest.amount) \(.taxWithheld.amount) \(.exemptInterest.amount) \(.interestPayments) \(.taxInGl.amount) \(.tax) \(.periodClosed)"'
done
core $books/tax-reports/NZD/2028-01/2028-12/lines/0 | jq -r '.lines[] | "\(.accountNumber) \(.customerName) \(.interest.amount) \(.taxWithheld.amount) \(.exemptInterest.amount)"'
```

| Period | Currency | Interest that was taxed | Tax withheld | Interest of the exempt | Interest payments |
|---|---|---:|---:|---:|---:|
| January 2028 | NZD | 222.83 | 64.80 | 2.74 | 5 |
| January 2028 | USD | 7.75 | 2.01 | 0.00 | 2 |
| 2028 | NZD | 2,645.84 | 773.26 | 64.62 | 60 |
| 2028 | USD | 91.86 | 23.77 | 0.00 | 24 |

The tax that the GL was credited with, `taxInGl`, is the tax of the report in each, and `tax` reads `agree`.

By account, in NZD, for the year:

| Account | In this guide | Interest that was taxed | Tax withheld | Interest of the exempt |
|---|---|---:|---:|---:|
| 99-0001-0500007-000 | `aroha` | 150.49 | 26.33 | 0.00 |
| 99-0001-0500031-000 | `hana_tiers` | 239.35 | 107.70 | 0.00 |
| 99-0001-0500058-000 | `hana_unused` | 44.30 | 19.94 | 0.00 |
| 99-0001-0500066-000 | `kowhai` | 0.00 | 0.00 | 64.62 |
| 99-0001-0500074-000 | `kauri` | 2,211.70 | 619.29 | 0.00 |

## Step 11: dormancy

`SNZD`, `SUSD` and `TNZD` set a dormancy period of 365 days, and the corporate products set none. Interest and tax are no use of an account, and neither is a reversal:

| Account | Last used on | By | Made dormant in the close of |
|---|---|---|---|
| `aroha_usd` | 2027-11-01 | The credit of step 3 | 2028-10-31 |
| `hana_unused` | 2027-11-01 | The credit of step 3 | 2028-10-31 |
| `hana_tiers` | 2027-12-06 | The credit of step 5 | 2028-12-05 |
| `aroha` | 2027-12-15 | The credit of step 6, whatever day it counts from | 2028-12-14 |
| `kowhai` | 2027-12-15 | The debit of step 6. The reversal of the day after is no use | 2028-12-14 |

So `makeDormant` counted 2 for 2028-10-31, `makeDormant` counted 1 for 2028-12-05, `makeDormant` counted 2 for 2028-12-14. The two accounts of Kauri Timber Limited are open, and `aroha_closing` is closed.

```sh
for date in 2028-10-31 2028-12-05 2028-12-14; do core $books/eod-runs/$date | jq -r '"\(.businessDate) \(.steps[] | select(.step == "makeDormant") | .counted)"'; done
for a in $all; do core $books/accounts/$a | jq -r '"\(.accountNumber) \(.accountState) \(.unusedSinceDate)"'; done
core $books/accounts/$hana_unused/state-changes/0
```

The change is by `eod`, and says why. A dormant account takes money in and gives none out, until an operator makes it open again:

```sh
debit 50 $hana_unused 50.00 NZD                                   # refused: accountDormant
credit 51 $hana_unused 50.00 NZD                                  # posted
core $books/accounts/$hana_unused | jq -r .accountState           # dormant
state open-1 $hana_unused open "The customer came in"
debit 52 $hana_unused 50.00 NZD                                   # posted
```

## Step 12: the books

```sh
core $books/proof-runs -d '{"requestId": "proof-demo"}' | jq '{outcome, books}'
core $books/trial-balance | jq -r '.currencies[] | "\(.currency) \(.balanced)"'
core $books/subledger-comparison | jq .agrees
after=0; while :; do
  page="$(core $books/proof-runs/$after)"; echo "$page" | jq -r '.proofRuns[] | "\(.runBy) \(.books)"'
  [ "$(echo "$page" | jq .more)" = true ] || break; after="$(echo "$page" | jq -r '.proofRuns[-1].proofRunId')"
done | sort | uniq -c
core $books/interest-comparison
```

The proof run says `agree`. There are 427 proof runs by `eod`, one for each business date from 2027-11-01 to 2028-12-31, and one by `local`, and each says `agree`. The comparison of interest reads `agree`, with no differing account.

## Step 15: the single customer view

As at 2029-01-01, with the 50.00 of step 11 paid in and out again:

```sh
core $books/customers/C100002/single-customer-view
core $books/single-customer-views/C000000 | jq -r '.views[] | "\(.customerNumber) \(.protectedDeposits) \(.total.amount) \(.cover.amount) \(.excess.amount)", (.accounts[] | "  \(.accountNumber) \(.principal.amount // .balance.amount) \(.interest.amount // "-") \(.protectedAmount.amount // .notProtectedReason)")'
```

| Customer | Account | Principal | Accrued interest | Interest | Protected |
|---|---|---:|---:|---:|---:|
| `C100001` | `aroha` | 3,459.44 | 12.86911680 | 12.87 | 3,472.31 |
| `C100001` | `aroha_usd` | USD 1,016.48 | 1.57554400 |  | Not protected |
| `C100002` | `hana_tiers` | 11,639.07 | 20.58111700 | 20.58 | 11,659.65 |
| `C100002` | `hana_unused` | 1,026.01 | 3.81675720 | 3.82 | 1,029.83 |
| `C100003` | `kowhai` | 1,573.62 | 5.85386640 | 5.85 | 1,579.47 |
| `C100004` | `kauri` | 121,722.01 | 188.66911550 | 188.67 | 121,910.68 |
| `C100004` | `kauri_usd` | USD 10,057.17 | 6.23544540 |  | Not protected |

| Customer | Protected deposits | Total | Cover | Excess |
|---|---:|---:|---:|---:|
| `C100001` | 1 | 3,472.31 | 3,472.31 | 0.00 |
| `C100002` | 2 | 12,689.48 | 12,689.48 | 0.00 |
| `C100003` | 1 | 1,579.47 | 1,579.47 | 0.00 |
| `C100004` | 1 | 121,910.68 | 100,000.00 | 21,910.68 |

The accounts in USD are in the views, not protected, `foreignCurrency`, and add nothing. The account that was closed is in none.

## Step 9: a run that stops

A month of dates is asked for, and `bank-worker` is stopped while it is at work:

```sh
core $books/closed-business-dates -d '{"businessDate": "2029-01-31"}'
until [ "$(core $books/business-date | jq -r .businessDate)" \> 2029-01-04 ]; do sleep 0.2; done
aspire resource bank-worker stop --apphost src/AppHost

core $books/business-date | jq '{businessDate, state, takingBusiness}'
stopped="$(core $books/business-date | jq -r .businessDate)"
core $books/eod-runs/$stopped | jq -c '.run, .steps[]'
credit 60 $aroha 1.00 NZD                                          # 503: try again later
curl -s http://localhost:14410/health | jq -c '.checks[] | select(.name == "core:eod")'
```

The state is `closing`, and stays so. When the stop fell between two dates it reads `open`: start `bank-worker`, and stop it again. The run is `underWay`, with the steps that ended, and those that have not. `core:eod` of `bank-api` is `degraded` and names the step at which the run stands. Now start it again:

```sh
aspire resource bank-worker start --apphost src/AppHost
until core $books/closed-business-dates/2029-01-31 | jq -e '.state == "closed"' > /dev/null; do sleep 2; done
core $books/eod-runs/$stopped | jq -c '.run, .steps[]'
for a in $all; do core $books/accounts/$a/accruals/$stopped | jq -r --arg d $stopped --arg a $a '"\($a) \([.accruals[] | select(.businessDate == $d)] | length)"'; done
core $books/interest-comparison | jq -r .interest
```

The run of the date reads `ended`, with each of the five steps once: those that had ended keep the times that they had, and the others have later ones. Each account has one accrual for it, but the closed one, which has none.

Nothing of all this logged an error. This finds no log:

```sh
for host in bank-api bank-worker; do aspire otel logs $host --apphost src/AppHost --severity Error; done
```

## Steps 13 and 14: the tests

**Step 13, random business**, is one test. It draws 399 business dates of business from a seed, and holds every interest payment and every tax to a calculation of its own:

```sh
export MYBANK_TEST_SQLSERVER="$(MYBANK_TEST_SQLSERVER_TMPFS=1 tests/test-server/start.sh)"
dotnet test tests/Core.Interest.Tests --filter FullyQualifiedName~RandomYearTests --logger "console;verbosity=detailed"
```

It takes some minutes, and writes what the seed drew. What steps 9 and 10 cannot show by hand is in `StopTests`, `RunTests`, `EodLockTests` and `CatchUpTests` of `tests/Core.Eod.Tests`.

**Step 14, the rest of the bank.** The last run of CI on `master` has passed, with no Fineract, and nothing of the outward contract or of the modules above the new core has changed since PE opened:

```sh
gh run list --branch master --limit 1
git log --oneline 86c42eb..HEAD -- docs/contracts src/Channels src/Payments src/Backends.Port src/Backends.Fineract legacy   # nothing
```

## What is measured on the way

The demo was shown on 2026-12-29, and these two figures were not taken then. They can still be taken, by whoever shows it again.

**What a close costs with the accounts of the demo.** After step 8, from the record of the runs: how long the year took, from the start of its first close to the end of its last.

```sh
from="$(core $books/eod-runs/2028-01-01 | jq -r .closingSinceDateTime)"
to="$(core $books/eod-runs/2028-12-31 | jq -r .closedDateTime)"
echo "$(( $(date -d "$to" +%s) - $(date -d "$from" +%s) )) seconds for 366 business dates"
```

It goes into row 31 of section 7 of the roadmap, which has the same figure for three accounts: 123 seconds.

**The memory that a run of the tests needs at its peak**, on a test server that was made for it. This removes the test server, with every database in it:

```sh
tests/test-server/remove.sh
export MYBANK_TEST_SQLSERVER="$(MYBANK_TEST_SQLSERVER_TMPFS=1 tests/test-server/start.sh)"
dotnet test &
while kill -0 $! 2> /dev/null; do docker stats --no-stream --format '{{.MemUsage}}' mybank-test-sqlserver; sleep 5; done | sort -h | tail -n 1
```

It goes into the same row, and into the consequences of [ADR 0002](../adr/0002-database-and-schema-management.md), which expected 3 to 6 GB. The files of the databases are on tmpfs, and are part of the figure.

## When it has been shown

The demo was shown on 2026-12-29, and PE closed on that day, by a change of its own to [../README.md](../README.md), "Current work", to the [map of the roadmaps](../roadmaps/README.md) and to the roadmap's tracking table.
