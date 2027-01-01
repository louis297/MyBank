---
title: Money, currency and rounding
status: accepted
language: en
created: 2026-12-17
updated: 2027-01-01
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/consumers/mywealth.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/adr/0009-accrual-interest-payment-and-withholding-tax.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/pe1-products.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/features/pe7-the-dcs-single-customer-view.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg9-transform-and-package.md
  - docs/features/mg8-the-parallel-run.md
---

# Money, currency and rounding

## Context

Every part of the bank handles amounts: a posting line, a balance, a hold, a statement entry, a payment instruction, a day's interest, a tax amount. Amounts pass between modules, through the backend port, into the database and out to consumers. If each place had its own idea of what an amount is, the bank's figures would not agree with each other.

Two things were agreed before this ADR. The ledger is multi-currency from the first day: every posting balances for each currency, and nothing converts between currencies ([../overview.md](../overview.md), sections 3 and 4.4). And the first consumer sends and expects amounts with at most four decimal places, as JSON numbers ([../consumers/mywealth.md](../consumers/mywealth.md), sections 3 and 5).

Seven facts shape the decision:

- **Binary floating point cannot hold a cent.** `0.10` has no exact form in a `double`. Sums of such values drift, and a ledger whose postings must balance exactly cannot be built on them.
- **A currency has a smallest unit, and it is not the same for every currency.** ISO 4217 gives NZD and USD two decimal places, the yen none, and the Kuwaiti dinar three. Nothing smaller can be paid: no clearing system and no other bank takes a fraction of a cent. (In New Zealand, cash is rounded to ten cents at the till. That is a rule for cash, and this bank handles none.)
- **A day's interest is usually smaller than the smallest unit.** NZD 100.00 at 3% a year earns 0.0082 a day. Rounded to a cent each day, that is 0.01 a day and 3.65 a year, where 3.00 is owed. So a calculation needs more decimal places than money has, and the place where the rounding is done decides what a customer is paid.
- **Rounded amounts do not add up.** The sum of rounded amounts is not the rounding of their sum. The ledger allows no tolerance: every posting balances, and the subledger agrees with the GL, to the last minor unit. So a rounding difference must either be made impossible or be given a place.
- **The bank's figures are checked from outside, to the cent.** The closing demo of the Products and EOD roadmap compares a year of interest and RWT with a hand calculation. The parallel run compares every account with Fineract. A consumer adds its statement entries up against the statement balance. The rules must be few, the same everywhere, simple enough to repeat on a spreadsheet, and must give the same result on any machine.
- **An amount the bank is given is not the bank's to change.** A customer's payment instruction, a transaction read from a backend, a line of a migration package: to round one of these is to change someone's money without telling them.
- **Amounts cross boundaries that have different habits.** A JSON number is decimal text, but many readers turn it into binary floating point, and so do most generated clients. Fineract's API gives amounts as JSON numbers. Text written by a program depends on the machine's culture: a decimal point in one place is a decimal comma in another.

This ADR settles which currencies the system can represent, and their decimal places; the types for an amount, in code and in the database; what happens to an amount with too many decimal places; the amounts a calculation works with before rounding; the rounding mode, and the places where rounding is done; where a rounding difference goes; and how an amount is written on the wire.

It does not settle any table or the shape of a posting (CL3), which currencies the bank keeps accounts in (CL2, CL3), rates, tiers, day count and the interest formula (PE1, PE2), how accrual is recorded (PE2), the rules of RWT (PE4), the field names of an amount on the outward contract (ADR 0006, CH1), Fineract's own currency settings (LG2), or how Fineract rounds (LG6, MG8).

## Decision

### Currency

1. A currency is named by its ISO 4217 alphabetic code: three capital letters (`NZD`, `USD`). The code is matched exactly. Numeric codes and currency symbols are not used anywhere.
2. The type is `Currency`, in `Primitives`. It carries the code and the number of decimal places of the currency's **minor unit**, as ISO 4217 gives it. A `Currency` can be made only for a code in a table that `Primitives` holds in code. The table is not in the database and not in configuration: how many decimal places a currency has is a fact about the world, the same in every module and every environment, and the channel layer and the payments module need it without asking a core.
3. The table starts with four currencies:

   | Code | Decimal places | Why it is in the table |
   |---|---|---|
   | `NZD` | 2 | The bank's home currency. |
   | `USD` | 2 | Foreign-currency accounts. The first consumer has one. |
   | `JPY` | 0 | So that tests cover a currency with no decimal places. |
   | `KWD` | 3 | So that tests cover a currency with three. |

   A currency is added by a change to this table in code. The amount columns of point 12 hold four decimal places, so a currency with more cannot be added without an amendment.
4. Being in the table means only that the system can represent the currency. Which currencies a core keeps accounts and GL balances in is reference data of that core (CL2 and CL3 for the new core, LG2 for Fineract).
5. Nothing converts between currencies. There is no exchange rate, no base currency and no total across currencies. A figure that covers several currencies is given once for each: the trial balance, for example. An account is in one currency for its whole life.

### Money

6. The type is `Money`, in `Primitives`: an amount and a `Currency`. The amount is a .NET `decimal`. `Money` holds only whole minor units. Making one from an amount with more decimal places than its currency has fails; it does not round. Zeros at the end do not count: 10.5000 is a valid amount of NZD, and it is the same money as 10.50.
7. `Money` may be negative, zero or positive: a balance can be negative. Whether a given field may be zero or negative is for its spec. The amount of a movement (a posting line, a statement entry, a payment instruction) is greater than zero, and its direction is told beside it.
8. `Money` can be added to, subtracted from and compared with money of the same currency, and it can be negated. Doing any of these across two currencies is a programming error and throws. It is never answered by a conversion. There is no implicit conversion between `Money` and `decimal`, and `Money` has no multiplication or division that gives `Money`: money times a factor is an unrounded amount (point 20).
9. `Money` holds at most 15 digits before the decimal point, in code as in the database. An operation whose result would be larger fails.
10. Every amount in business code is a `Money` or an unrounded amount (point 19), never a bare `decimal`: in a module's public interface, on the backend port, in an internal event, in domain code. No amount, rate or other factor in the calculation of an amount is ever a `double` or a `float`. A rate is a `decimal`.
11. `Primitives` is the only code that turns an amount into text or reads one from text. It does so in the invariant culture, in one form (point 34). The culture of the machine or of a request never changes how an amount is read or written.

### Amounts in the database

12. Money is stored as an amount and a currency. An amount column is `decimal(19,4)`, for every currency: an amount of NZD is stored with two decimal places that are always zero. A currency column is `char(3)` with the binary collation `Latin1_General_100_BIN2`.
13. Every stored amount can be read together with its currency inside its own module schema. The currency is a column of the same row, or of the row that the amount's row belongs to (an account, for example). The table's spec says which. A currency is never implied by configuration or by a default.
14. A schema script uses no `float`, `real`, `money` or `smallmoney` column. A rate is a `decimal` column whose precision and scale are set by its spec.
15. The mapping of `Currency`, `Money` and the unrounded amount to columns is written once, in `Platform`, and every `DbContext` uses it. The database does not know a currency's decimal places: `decimal(19,4)` accepts 10.0050 for NZD. Only the types keep such an amount out.

### Amounts the bank is given

16. An amount that reaches a module from outside it is taken exactly as it is, or refused. It is never rounded, cut or padded. It is refused when it has more decimal places than its currency (zeros at the end aside), when its currency is not in the table of point 3, or when its currency is not the currency of the account it is for.
17. What "refused" means depends on where the amount came from:
    - In a request on the outward contract, the request is refused with the error kind `invalidRequest` (ADR 0006 point 43).
    - In an answer from a backend, the adapter fails for that item and does not repair it. Intake then stops at that item, and the feed stops (ADR 0005 point 21). A backend that hands over a fraction of a cent has to be understood, not smoothed over.
    - In a migration package, a stated cleansing rule decides (MG6). There is no silent fix.
18. Only the code that calculated an amount may round it (points 23 to 25).

### Unrounded amounts

19. The type is `UnroundedAmount`, in `Primitives`: an amount and a `Currency`, kept to exactly eight decimal places, whatever the currency. It is the result of a calculation: a day's interest, an account's accrued interest. In the database it is a `decimal(23,8)` column, with its currency as in point 13.
20. An unrounded amount can be added to, subtracted from and compared with one of the same currency. Money times a `decimal` factor gives an unrounded amount, and money can be widened to one exactly. The only way back to money is rounding (point 23).
21. A calculation of an amount is carried out in `decimal`. Its intermediate values are not rounded. Its result is rounded to eight decimal places, half away from zero, as its last step. The spec that defines a calculation writes the formula in the order in which it is computed, multiplying before dividing, so that the same inputs give the same result everywhere.
22. An unrounded amount is never posted, paid, held, put on a statement entry or shown to a consumer. The ledger takes only `Money`.

### Rounding

23. **Rounding** turns an unrounded amount into money: to the nearest minor unit of its currency, with a half going **away from zero**. 0.125 becomes 0.13, and −0.125 becomes −0.13. There is one mode, for every currency, and for interest the bank pays as for interest it charges. It is what a person does by hand and what a spreadsheet's `ROUND` does.
24. A spec may name another mode for one amount when a rule from outside the bank requires it: tax law, for a tax amount. It says so in the rule that defines the amount.
25. Rounding is an operation of `UnroundedAmount`, in `Primitives`, and it names its mode in code. No default of the language or of a library is relied on: .NET's own default is half to even. No other code rounds an amount, and no SQL does (`ROUND`, or a cast to a smaller scale): a business rule is not moved into SQL (ADR 0002 point 23).

### Where rounding is done

26. **Round once, as late as possible.** A day's interest for an account is an unrounded amount. It is added, unrounded, to the account's accrued interest, which is also unrounded. Nothing is rounded until interest becomes money: the interest payment is the accrued interest, rounded.
27. After an interest payment the account's accrued interest starts again from zero. The **rounding difference**, which is at most half a minor unit and can go either way, is dropped. It was never in the ledger, so nothing has to be posted for it. Each interest payment is therefore right to within half a minor unit, however many days it covers and however small the balance.
28. PE2 decides whether accrued interest is posted to the GL before it is paid. If it is, what is posted is money, and for each account the GL follows the rounded running total: the amount posted for a day is the account's accrued interest, rounded, after that day, less the same figure for the day before. On any day the GL then differs from an account's unrounded accrued interest by at most half a minor unit, and the interest payment clears it exactly.
29. **Rounding is done for each account**, which is the level at which money is owed. A total over accounts is a sum of rounded amounts, never the rounding of a sum. So a total always agrees with its details, and the GL with the subledger.
30. **A tax amount is worked out from money.** RWT is calculated from an interest payment, which is money, and is rounded once for each interest payment. What the customer receives is the interest less the tax, by subtraction. Tax is never worked out from a day's accrual. A total reported to Inland Revenue is a sum of these amounts. The rules are for PE4.
31. **Money is split without a difference.** When an amount of money has to be divided into parts, the parts are money and add up to the whole exactly. `Money` has no division. `Primitives` has an operation that shares an amount out by weights, and the spec that uses it says which part gets an odd minor unit.

### Rounding differences

32. The bank has no GL account for rounding differences, and no posting exists only to make two figures agree. By points 26 to 31 no difference reaches the ledger: the difference of an interest payment is dropped before anything is posted, a tax amount and the net amount add up by subtraction, the parts of a split add up by construction, and a total is a sum of its details.
33. A spec that finds a case in which a difference cannot be avoided names the GL account for it in its own rules, and this ADR is amended.

### On the wire

34. On the outward contract an amount is a JSON **string** of decimal text: an optional minus sign, digits, and, when the currency has decimal places, a point and exactly that many digits. `"10.50"` is an amount of NZD, and `"1050"` an amount of JPY. There is no exponent, no separator of thousands, no plus sign, no space, and no leading zero other than a single one before the point. A balance carries its own sign, and zero is never written with one (ADR 0006 point 56).
35. The currency is always written beside the amount, as its code. It is never implied by the account or the route. An amount and its currency are one object (ADR 0006 point 55); CH1 names the fields that hold it.
36. What the bank writes is always in the form of point 34. What it reads may have fewer decimal places, or more when the extra digits are zeros: `"10.5"` and `"10.5000"` are both NZD 10.50. `"10.505"` in NZD is refused (point 16), and so is a JSON number in place of the string. Two amounts are the same when their values and currencies are the same, however they were written. This is what "the same content" means for an idempotency record.
37. The first consumer expects a JSON number with at most four decimal places. The bank never writes more decimal places than the currency has, which is two for NZD and USD, so it stays within the four. A string in place of a number is a difference of wire shape, and the consumer's adapter translates it (rule 1 of "Working with outside systems" in [../README.md](../README.md)).
38. Where the bank reads JSON that someone else designed, as with Fineract's API, the adapter reads the text of a number as a decimal, exactly, and never through binary floating point. Point 16 then applies.

### Checks and building

39. The architecture test checks points 10 and 25. In every project under `src/` except `Primitives`, it fails on a conversion between `decimal` and binary floating point (`double`, `float`, `Half`), and on a call to a rounding method of the base class library that takes a `decimal` (`Math.Round`, `decimal.Round`, `decimal.Floor`, `decimal.Ceiling`, `decimal.Truncate` and the like). A conversion of a `decimal` to an integer type counts as rounding: it cuts the fraction, or rounds a half to even, without saying so. The full list is kept with the test, and is written out in the SK4 spec.
40. The script tests of ADR 0002 point 31 check point 14. The test that compares each `DbContext`'s model with the database also checks that every column mapped from `Money`, `Currency` or `UnroundedAmount` has the type of point 12 or point 19.
41. The tests of `Primitives` use currencies with no, two and three decimal places. A test of a rule about amounts does not assume two.
42. `Currency` and `Money` are built by the first spec that carries an amount: CH2 or CL3, whichever is built first. `UnroundedAmount` and rounding are built by PE2, and the split of point 31 by the first spec that needs it.

## Consequences

What this gives:

- A posting balances exactly or it does not balance. No comparison of amounts anywhere has a tolerance.
- An amount cannot lose its currency, and two currencies cannot be added by accident. The mistake throws in the first test that reaches it.
- An interest payment differs from the unrounded interest by at most half a minor unit, for a balance of any size over a period of any length.
- There is no rounding account to explain or to reconcile. The GL agrees with the subledger to the last minor unit, and so does every total with its details.
- A year of interest can be repeated on a spreadsheet: eight decimal places a day, added up, rounded once at each payment.
- An amount that a customer or a backend gave is never changed. What does not fit is refused where it enters, with a reason.
- A new currency with no, two, three or four decimal places is one row in a table in code. No column and no rule changes.
- The same inputs give the same amounts on any machine and in any culture.

What it costs:

- There are two types for an amount, and a reader has to know which one a figure is. Going from one to the other is always a deliberate step.
- There are no shortcuts in arithmetic. Money times a rate is not money, and code that wants it to be has to say when it rounds.
- An amount takes 9 bytes and its currency 3. An unrounded amount takes 13. Most amounts are stored with two decimal places that are never used.
- Accrued interest is a figure outside the ledger. It has to be kept for each account, migrated, and reconciled on its own. The GL never shows a fraction of a minor unit.
- At each interest payment up to half a minor unit goes unpaid or is overpaid. Over many accounts and periods the two even out, but nothing makes them cancel for one account.
- Adding a currency is a code change and a deploy.
- The first consumer's adapter has to turn amounts from strings into numbers and back. A payment instruction with a fraction of a cent is refused where the consumer may have expected it to be accepted.
- A backend amount that does not fit stops the adapter for that item. That is deliberate, and it is more work than rounding would be.
- The architecture test forbids the rounding methods outside `Primitives`, and the conversion of a `decimal` to an integer, harmless uses included.

What is left open or is weaker than it looks:

- The database cannot tell a valid amount from one with too many decimal places for its currency (point 15). A value written past the types, by hand or by a mistake in a mapping, is found only when code reads it back.
- The driver may cut or round a `decimal` that has more decimal places than its column, without an error (from memory, not from its documentation). The types make sure that no such value reaches it. The spec that first stores an amount checks what the driver does.
- The architecture test finds named members. It cannot find arithmetic done on a bare `decimal`, or a format string that rounds (`"F2"`). Review catches those.
- The mode for RWT is the mode of point 23 unless Inland Revenue's own rule says otherwise. That rule has not been read. PE4 reads it, and names another mode by point 24 if it must.
- Eight decimal places were chosen with room to spare, not derived. Rounding a day's interest to eight places is wrong by at most 0.000000005. Over ten years of days that is less than 0.00002, far below half a minor unit even for a currency with three decimal places.
- `decimal` itself cuts a quotient at 28 significant digits. That is far finer than the eight decimal places kept, and it is the same on every machine. Fineract computes in Java, by other rules.
- What follows was seen on Fineract 1.16.1, through its API, in an informal check; LG2 and LG6 repeat it on the legacy bank's own data. The number of decimal places and the "in multiples of" setting belong to a deposit product, not to a currency, and a product can be given more or fewer decimal places than its currency has. An amount sent with more decimal places than the product has is rounded without an error, half to even, and one that rounds to zero is booked as a transaction of zero. Fineract's API gives an amount as a JSON number with six decimal places, whatever the product has. Interest is rounded once, when it is posted. At an exact half the posted amounts were rounded up, not to even, and why is not yet known. So a product that is set up with other decimal places than its currency's would hand the adapter amounts that point 17 refuses, and LG2 sets each product to the decimal places of point 3. The adapter never sends Fineract an amount that Fineract would have to round: `Money` holds none (point 6). Every difference that Fineract's rounding makes in the parallel run is written down as an allowed difference, or is a defect (MG8).
- Whether a GL account holds one currency or a balance for each currency is for CL3. Either fits point 5.
- Whether an interest payment that rounds to zero is posted, what happens to accrued interest when an account closes between payments, and interest the bank charges are for PE2.
- ISO 4217 is revised from time to time. A change to the decimal places of a currency in use would be a migration of data, not an edit to the table.

## Alternatives considered

- **`double`.** Every language has it and JSON readers default to it. It cannot hold 0.10 exactly, so sums drift and nothing balances. Ruled out before this ADR.
- **An integer count of minor units**, in code and in the database. Exact and small, and what card payment APIs use. But an amount cannot be read without its currency's decimal places, a mistake in them is wrong by a factor of 100 without any error, and a table cannot be read by eye. Unrounded amounts would still need a fraction. Rejected.
- **SQL Server's `money` type.** Eight bytes and four decimal places. It carries no currency, and it loses precision in multiplication and division inside SQL. Rejected.
- **A column scale for each currency**: `decimal(19,2)` for NZD. One table holds rows in several currencies, so a column cannot have the scale of one of them. Rejected.
- **A bare `decimal`, with the currency known from context.** Less code. Nothing would stop NZD being added to USD, or a day's interest being posted unrounded. Rejected.
- **A library for money (NodaMoney and others).** `Primitives` uses no package (ADR 0001 point 11), and the types needed here are small. Rejected.
- **Currencies in a database table, or in configuration.** A currency could be added without a deploy. But each module schema would need its own copy (ADR 0001 point 34), and the decimal places of a currency could then differ between modules or environments by mistake. Which currencies a core offers is reference data. What a currency is, is not. Rejected.
- **The whole ISO 4217 list in code.** About 180 rows, most of them currencies that no test has ever seen. Not pursued: a row is added when a currency is wanted.
- **Accounts kept to four decimal places**, because the first consumer allows four. An account could then hold NZD 0.0001, which no payment can move and no other bank can receive. Rejected.
- **Rounding or cutting an amount that has too many decimal places when it comes in.** Friendlier to a careless client. The customer's books and the bank's would then differ by a fraction, with no error on either side to say so. Rejected.
- **Rounding each day's accrual to the minor unit.** Everything would be money and everything could be posted each day. The error is up to half a minor unit for each account each day: for NZD 100.00 at 3% it turns 3.00 a year into 3.65. Rejected.
- **Unrounded amounts in the ledger**: postings with eight decimal places. The GL would show accrual exactly. But the ledger would hold amounts that no payment can settle, and each interest payment would leave a difference that needs a GL account. Rejected.
- **Carrying the rounding difference into the next interest period.** What an account is paid over its whole life would then be right to half a minor unit, not only each payment. Accrued interest would never return to zero, it could start a period below zero, and each account would differ from Fineract by a standing fraction in the parallel run. Rejected.
- **Half to even (banker's rounding).** It has no bias over many halves, and it is .NET's default. With eight decimal places a half almost never occurs in interest. In tax it does: 0.60 of interest at 17.5% is 0.105. There a person and a spreadsheet give 0.11, and half to even gives 0.10. Rejected, subject to Inland Revenue's rule (point 24).
- **Always rounding toward zero.** Simple, and never pays more than is owed. It is against the customer every time. Rejected.
- **A GL account for rounding differences.** Usual where differences cannot be avoided, in foreign exchange above all. Here they can be avoided, and such an account is also a place where other errors hide. Rejected (point 33 leaves the door open).
- **Fewer or more decimal places for unrounded amounts.** Four are too few: the error over a year can pass half a cent. Six would do for a year of a currency with two decimal places, and are thin for one with three over several years. The full precision of `decimal` would make a result depend on the order of operations and impossible to repeat on a spreadsheet. Eight were chosen.
- **Amounts as JSON numbers on the outward contract.** It is what the first consumer has today, and what Fineract does. The text of a number is exact. But readers and generated clients turn it into binary floating point, writers drop the zeros at the end or use an exponent, and an API description cannot say how many decimal places a number has, where it can give a pattern for a string. Banking APIs in JSON that take their fields from ISO 20022 commonly use a string (from memory; CH1 checks it). Rejected. The cost is one conversion in each consumer's adapter.
- **Integer minor units on the wire.** The same objection as in code: a reader has to know the currency's decimal places, and is wrong by a factor of 100 if it does not. Rejected.

## Amendments

- **2026-12-20, "What is left open"** ([LG2](../features/lg2-reference-data.md) R8). Each deposit product of the legacy bank has the decimal places of its currency, from the table of point 3: two for NZD and two for USD. Fineract itself would have accepted any number from 0 to 6, and a product in a currency that is not selected. Withholding tax was seen to be rounded to the product's decimal places half to even (interest of 0.60 gave tax of 0.10), where point 23 would give 0.11; LG6 verifies it.
- **2026-12-20, "What is left open"** ([LG6](../features/lg6-verifying-fineracts-behaviour.md), verified on Fineract 1.16.1 on the legacy bank). Verified: Fineract gives every amount of a savings account and a savings transaction with six decimal places (LG6 R13); an amount with too many decimal places is rounded half to even without an error, and one that rounds to zero is booked as zero (LG6 R14); withholding tax is rounded half to even, and a tax that rounds to zero is not booked (LG6 R16); "in multiples of" changed nothing that was seen (LG6 R17). Corrected: interest at an exact half is rounded to even, not up, as the setting `rounding-mode` says; in 21 tries at two rates every exact half went to the even digit (LG6 R15). Added: Fineract works out interest on a balance from which the tax withheld was never taken off (LG6 R18). Each of these is a difference to expect in the parallel run, and MG8 decides whether it is allowed (LG6 R65).
- **2026-12-22, points 15 and 42** ([CH2](../features/ch2-the-channel-store-the-backend-port-and-intake.md) R1 to R3 and R7). `Currency` and `Money` are built by CH2, with their mapping to columns in `Platform`. `Primitives` writes an amount as text from CH2 on. Reading an amount from text is built by the first item that reads one: CH9 for a backend's number (point 38), CH4 for a request (point 36).
- **2026-12-22, "What is left open"** ([CH2](../features/ch2-the-channel-store-the-backend-port-and-intake.md) R8, as seen on SQL Server 2022 with `Microsoft.Data.SqlClient` 8.0.0). The driver does not cut a `decimal` that has more decimal places than its column, and does not refuse it. The value is rounded half away from zero, with no error: `1.00005` sent into a `decimal(19,4)` column was stored as `1.0001`, `-1.00005` as `-1.0001`, and `1.00004` as `1.0000`, with the parameter's type declared and without. A test of CH2 holds this. So only the types keep such an amount out, as point 15 says.
- **2026-12-22, points 11 and 36** ([CH4](../features/ch4-payment-instructions.md) R8). `Primitives` reads an amount of the outward contract from text, built by CH4. Fewer decimal places than the currency has are taken, more only when the extra digits are zeros, and nothing is rounded. The Fineract adapter reads a backend's number as a decimal itself (CH9 R10).
- **2026-12-24, point 36** ([CH11](../features/ch11-work-that-holds-up-other-work-and-small-corrections.md) R11). The text of an amount that the bank reads has at most 21 characters: a minus sign, 15 digits, a point and four decimal places, which is the `maxLength` of the contract description. A longer text is refused, whatever its characters are, so the zeros at the end that point 36 allows are no longer without a limit. Nothing that the bank writes is that long.
- **2026-12-24, Context and "What is left open"** ([ADR 0008](0008-postings-value-dates-and-balances.md) points 1 to 13). The two things that this ADR leaves to CL3 are settled as directions by ADR 0008, and the specs of CL fix the tables. A GL account holds one currency, from the moment it is opened and for good: what the bank keeps in two currencies it keeps in two GL accounts, and the amount of a posting line is in the currency of the line's GL account. A posting is a set of at least two posting lines, recorded whole or not at all, and each line is one debit or one credit of a `Money` greater than zero, with the side written beside the amount, as point 7 says of a movement. A posting may hold lines in more than one currency when each currency balances alone, and nothing converts, as point 5 says. Which currencies the new core keeps accounts and GL balances in is still CL2's and CL3's (point 4).
- **2026-12-24, points 4 and 13, and "What is left open"** ([CL3](../features/cl3-the-gl-and-the-posting-engine.md) R5 and R7). The currencies that the new core keeps its books in are the ledger currencies: a record that an operator adds to, and that nothing is removed from. A GL account is opened only in one of them. No schema script inserts one. The currency of a posting line is a column of its own row, and a foreign key keeps it the currency of the line's GL account.
- **2026-12-24, point 4** ([CL2](../features/cl2-customers-and-accounts.md) R12). The new core keeps accounts in each ledger currency in which its chart has a GL account that accounts stand under. It has no other record of the currencies of its accounts.
- **2026-12-24, point 5** ([CL2](../features/cl2-customers-and-accounts.md) R3). In the new core a foreign key keeps an account to the currency of the GL account that it stands under, and nothing of an account ever changes.
- **2026-12-24, point 13** ([CL7](../features/cl7-postings-to-an-account.md) R3). The currency of a kept balance is a column of its own row, and a foreign key keeps it the currency of the account.
- **2026-12-25, point 13** ([CL5](../features/cl5-holds-account-freezes-and-account-states.md) R3 and R4). The currency of a hold is a column of its own row, and a foreign key keeps it the currency of the account. The amount on hold has no column for its currency: it is in the currency of its balance row.
- **2026-12-25, point 5, as built** ([CL6](../features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R4). The trial balance has its totals once for each ledger currency, and no figure over the currencies. Whether it is balanced as a whole is a word, and no figure.
- **2026-12-25, Context** ([PE1](../features/pe1-products.md) R9, R10 and R14). Rates, tiers and the day count are fixed by PE1. The formula of a day's interest, its order and its rounding are still PE2's.
- **2026-12-25, points 10 and 14** ([PE1](../features/pe1-products.md) R5 and R9). An annual rate is a percentage a year: a `decimal` from 0 to 100 with at most four decimal places, in a type of `Core.Products`, stored in a `decimal(7,4)` column. Nothing rounds a rate: one with more decimal places is refused.
- **2026-12-25, point 13** ([PE1](../features/pe1-products.md) R4). The currency of the amount from which a tier begins is a column of its own row, and foreign keys keep it the currency of the product.
- **2026-12-25, point 21** ([PE1](../features/pe1-products.md) R14). A day count gives two whole numbers, the days that a date counts as and the days of a year, and never a quotient. So a calculation can multiply before it divides.
- **2026-12-26, point 28** ([ADR 0009](0009-accrual-interest-payment-and-withholding-tax.md) points 14 to 18). Accrued interest is posted to the GL, at each close, by the rounded running total that this point describes. The amounts of many accounts are added up into one posting, a debit of interest expense and a credit of interest payable. So interest payable holds the sum of the rounded accrued interest of its accounts, and nothing smaller than a minor unit reaches the ledger.
- **2026-12-26, "What is left open"** ([ADR 0009](0009-accrual-interest-payment-and-withholding-tax.md) points 6, 21, 24, 29 and 30). What was left to PE2 is settled. Accrued interest that rounds to zero is not paid: no posting of zero is made, and it stays accrued until it has grown to a minor unit. An account is closed only when its accrued interest rounds to zero: one that has accrued more is first paid its interest off the cycle, and what is then left is a rounding difference, which is never paid. The bank charges no interest: a day on which the balance is zero or below earns nothing.
- **2026-12-26, points 19 to 22** ([PE2](../features/pe2-accrual-and-interest-payment.md) R2). An unrounded amount is made in three ways: from the `decimal` that a calculation ended with, which the type rounds to eight decimal places as it takes it, and that rounding is nowhere else; from money, exactly; and as zero. Money times a `decimal` factor gives one, made as from a calculation. It has at most 15 digits before the point, can be negated, and is multiplied and divided by nothing. Its text has exactly eight decimal places, with no sign for zero. Nothing reads one from text, and only operator routes write one.
- **2026-12-26, points 23 to 25** ([PE2](../features/pe2-accrual-and-interest-payment.md) R3). The operation that rounds is given its mode by the caller, and there is one mode so far, half away from zero. A second operation gives the rounding difference, as an unrounded amount. PE4 adds a mode if the rule that it reads needs one.
- **2026-12-26, point 42** ([PE2](../features/pe2-accrual-and-interest-payment.md) R2 to R4). PE2 builds `UnroundedAmount` and rounding in `Primitives`, and the mapping to a column in `Platform`.
- **2026-12-26, point 42, as built** ([PE2](../features/pe2-accrual-and-interest-payment.md) R2 and R3). `UnroundedAmount` and the rounding mode are in `Primitives`, and `Money` times a factor gives an unrounded amount. A caller that names no mode rounds nothing: the value that the language gives an unset mode is none of the list.
- **2026-12-26, points 15 and 40, as built** ([PE2](../features/pe2-accrual-and-interest-payment.md) R4). `Platform` maps an `UnroundedAmount` to a `decimal(23,8)` column, with its currency from a column of the same row. The column holds every unrounded amount, and nothing that is none, so nothing is checked when one is read. The test that compares each model with the database fails for one that is mapped to a column of another type.
- **2026-12-26, points 24 and 30, and "What is left open"** ([PE4](../features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R11). Inland Revenue's rule was read: the guide IR283 of April 2025, the file specification V1.6 of February 2026, the Income Tax Act 2007 and the Tax Administration Act 1994. None of them names a rounding mode for RWT, and the file takes whole cents. So the tax of an interest payment is rounded half away from zero, which is the mode of point 23, and `Primitives` gets no second one. The tax rule names the mode itself: if a rule is found that names another, it is named there. A tax that rounds to zero is not booked.
- **2026-12-26, point 10** ([PE4](../features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R8). A tax rate is a percentage from 0 to 100 with at most two decimal places, in a type of `Core.Interest`, stored in a `decimal(5,2)` column. Money times a tax rate, divided by one hundred, has at most eight decimal places, so it is an unrounded amount with nothing rounded away.
- **2026-12-27, point 24** ([PE7](../features/pe7-the-dcs-single-customer-view.md) R4). The rule of New Zealand's Depositor Compensation Scheme was read: the Deposit Takers Act 2023 and the Deposit Takers Regulations 2025. Neither names a rounding mode for accrued interest. So the single customer view rounds the accrued interest of an account half away from zero, which is the mode of point 23 and what an interest payment would pay, and `Primitives` gets no second one. The protection rule names the mode itself. A draft guideline of the Reserve Bank, of October 2025, names bankers rounding for the amounts of a file that a later standard asks for. When the bank builds that file, its amounts are rounded as the rule that is then in force says.
- **2026-12-30, point 17** ([MG6](../features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md) R25 to R28 and R35). The legacy bank that a migration reads holds the amount that this point is about: some of its accounts have a balance with a digit in the third decimal place, written into Fineract's database on purpose. The legacy tooling's control report writes such an amount as it is and rounds nothing. The cleansing rule for it is still to be written, and is MG2's.
- **2026-12-31, point 17** ([MG2](../features/mg2-data-profiling-and-the-mapping-spec.md) R26, R35 to R37). The cleansing rule for an amount that a package may not hold is `CR7`: the balance is taken from the account's transactions, when they give one at or above zero and in whole minor units, and the rule names the account with both figures. An amount that this does not put right stops the transform, and no package is written. MG9 builds it.
- **2026-12-31, point 17, as built** ([MG9](../features/mg9-transform-and-package.md) R7, R8 and R11). `CR7` is built as written, and it rounds nothing. An account whose transactions do not give a balance at or above zero and in whole minor units stops the transform, whatever balance the legacy bank shows for it. An amount in a data file of a package is a decimal as text, exact, and in whole minor units, but for the accrued interest that an account brings, which is the figure as the extract has it. The cleansing report and the control totals say what the legacy bank held, and keep a third decimal place where it had one: a load books neither.
- **2027-01-01, "What is left open" and point 23, two rounding modes in a parallel run** ([MG8](../features/mg8-the-parallel-run.md) R25 and R26). Each core keeps its own mode, and neither is changed to agree with the other. The comparison of the two allows interest to differ by one and a half minor units: half a minor unit for the rounding of each core, and half for the opening accrued interest, which came with the decimal places of the currency (`AD6`). It allows tax to differ by one minor unit, half for each core (`AD7`). The comparison itself rounds nothing: each rule is an inequality over amounts as they were booked.
