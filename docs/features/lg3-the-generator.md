---
title: "LG3: The generator"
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
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/consumers/mywealth.md
  - docs/features/lg1-fineract-running-locally.md
  - docs/features/lg2-reference-data.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
---

# LG3: The generator

The third item of the [LG roadmap](../roadmaps/lg-legacy-bank.md). It stands on [LG1](lg1-fineract-running-locally.md), for the client and the command, and on [LG2](lg2-reference-data.md), for the products, the currency table and the account number. It relies on [ADR 0001](../adr/0001-modules-and-hosts.md) points 47 and 48, and on [ADR 0003](../adr/0003-clock-and-business-date.md) point 18: the generator books on Fineract's business date and never moves it.

## Summary

LG3 gives the legacy bank its customers, its accounts and its daily business. The generator makes them from a seed, as a plan, without Fineract, and then books a plan through Fineract's API.

It adds:

- the input of a bank (a seed, the first business date, the number of customers) and the default bank, written once in `Tooling`;
- the draw: the one way the generator turns the seed into a number;
- the plan of a business date: the customers and accounts opened on it, and the deposits, withdrawals, holds, releases and closings of it, each as a step with a reference of its own;
- three corporate customers, each with an account in NZD and one in USD, whose account numbers are the same for every seed and every size;
- two more verbs of the command: `plan <business date>`, which writes a plan and asks nothing of Fineract, and `book`, which carries out the plan of Fineract's business date. Run again, `book` books nothing twice;
- live checks of what `book` booked;
- a section of `legacy/README.md`.

It makes the choices the roadmap left to it (LG roadmap, section 7):

| Row | Choice | Rule |
|---|---|---|
| 3 | What "the same bank" means for the generator: the text of every plan. With it the customer numbers, the account numbers, the references and the amounts are the same. | R19 |
| 12 | The size: 100 ordinary customers on the first business date and three corporate ones, and 44 steps on average on a later business date. Booking was seen to take about two minutes for the first business date and 8 to 12 seconds for a later one. The stretch stays with LG4. | R2, R32 |
| 13 | The first business date of the default bank, 2026-11-01. The roadmap left it to LG4. It is written here because the generator is the first code that needs one. LG4 sets Fineract's business date to it. | R2 |

LG3 leaves these to later items:

- setting and moving Fineract's business date, the stretch of business dates, what posts interest, and the one command that builds the baseline: LG4. `book` books the business date Fineract has, and refuses a Fineract that has none (R22);
- closing an account that has held money. Fineract was seen to close such an account without paying the interest it had earned (see "What this spec takes from Fineract as seen"). The item that wants a closed account with a history changes R8 and R14. MG6 did, for a bank with dirty data: its R13 closes such accounts without paying the interest, on purpose;
- a credential for a corporate customer: CH7. Here a corporate customer is a customer on the corporate products, and no more;
- the counterparty and the reference text of a movement of money: CH. A transaction of the generator carries an amount, a date and its reference;
- undone and back-dated transactions, transfers between accounts, dormancy, and every kind of dirty data: LG6 and MG6 (LG roadmap, principle 6). MG6 took them up, for a bank with dirty data: its R12, R16 and R17 plan long unused accounts, undone transactions and back-dated ones. It plans no transfer between accounts, and none is made (MG6 R9);
- another bank than the default one: the item that first needs it, MG or CX4, adds the way to name its input (R2). MG6 added it (MG6 R2 to R4).

## Rules

The words of LG1 and LG2 hold here: the tooling, an answer, a refusal, a failure, an error code, `<CUR>`. Words added below.

- **The input** is what R1 lists. **The default bank** is the input of R2.
- `D` stands for the business date that is planned or booked.
- An **ordinary customer** is a person, on the savings products. A **corporate customer** is one of the three of R6, on the corporate products.
- A **customer number** is the generator's identifier of a customer (R5).
- An account is **in use** or **unused** (R8).
- A **step** is one thing the generator does on one business date: it opens a customer or an account, deposits, withdraws, holds, releases a hold, or closes an account.
- **The plan** of a business date is the ordered list of its steps (R16).
- A **generator reference** is the text by which the generator names one step (R17). Where this spec says "reference", it means this one. It is not a booking reference, which the payments module issues.
- The **planned balance** and the **planned available** of an account are R11's.
- A **look** is a read by which `book` finds out whether Fineract holds a step. After it the step is **as planned**, **missing** or **different** (R25).

### The input

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The input** is four values, and the type `BankInput` in `Tooling` holds them. The **seed**: a whole number from 0 to 2,147,483,647. The **first business date**: a calendar date, not earlier than 2009-01-01, the date of LG2 R6. **Customers**: the number of ordinary customers opened on the first business date, from 1 to 20,000. **Dirty data**: yes or no ([MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) R1). With dirty data the first business date is not earlier than 2011-01-01. Values outside these give no input. The plan of a business date follows from the input and that date alone: the generator reads no file, no environment variable, no clock and nothing of Fineract, and keeps nothing between two runs. | LG roadmap, item LG3 and principle 3 | Tests |
| R2 | **The default bank** is written once, in the code of `Tooling`: the seed `1`, the first business date `2026-11-01`, `100` customers, and no dirty data. Beside it stands a second, the migration bank ([MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) R2). A command that is told no bank plans and books the default bank. Another is named by input words on the command line (MG6 R3), and by no file and no environment variable (LG1 R20). The date is in the past, is the first day of a month, so that the roadmap's five to six weeks cross one month end, and has no 29 February near it. LG4 sets Fineract's business date to it, and kept it when it fixed the stretch (LG4 R5 and R17). Another seed gives another bank (CX4), and more customers give a larger one. | LG roadmap, section 7 rows 12 and 13 | Tests |

### A draw

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R3 | **A draw** is how the generator gets a number from the seed, and it is the only way. A draw has a name, a text. Its value is the first eight bytes of the SHA-256 of the text `<seed>/<name>` in UTF-8, read as an unsigned whole number of 64 bits with the first byte highest. The seed is written in decimal digits with no leading zero. A draw **from a to b**, two whole numbers with a not above b, is a plus the value modulo (b − a + 1): both ends can come out. **One chance in n** holds when the value modulo n is zero. The tooling uses no random number generator of the runtime for the plan: the sequence of a seeded `Random` is not promised to stay the same from one version of .NET to the next. | LG roadmap, principle 3 | Tests |
| R4 | **The name of a draw** says what the draw decides, and names the customer number or the account number and the business date that it concerns, where there is one. Two draws never share a name. So the value of a draw does not depend on the order in which draws are made, and a draw added later moves no other. The names are the code's, and this spec does not list them: R19 pins what comes out of them. | LG roadmap, section 7 row 3 | Tests (R19); review |

Values of R3, for the tests. With the seed `1`, the name `test` gives 17997304406493222647, and the empty name gives 1165670751537207829. With the seed `2`, the name `test` gives 17346086251309987045. The first of these gives 7 from 0 to 9, 6 from 1 to 6, 260104 from 100 to 500000, and is not one chance in 5.

### Customers and accounts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **Customer numbers.** A customer has a customer number: the letter `C` and six digits, from `C000001`, given in the order in which the plan opens customers. The three corporate customers come first. Then come the ordinary customers of the first business date, and then those of each later business date, in order. In Fineract the customer number is the external id (`externalId`) of the customer, which Fineract keeps unique. Fineract's own id of a customer, and its own `accountNo` for one, are not the same in two builds of a bank, and the plan holds neither. | LG roadmap, section 7 row 3 | Tests |
| R6 | **Corporate customers.** Every bank has three, whatever its seed and its size: `C000001`, `C000002` and `C000003`, each an entity, named `Demo Corporate 1 Limited`, `Demo Corporate 2 Limited` and `Demo Corporate 3 Limited`. Each is opened on the first business date, and so are its two accounts: one on `CNZD` with the suffix `000`, one on `CUSD` with the suffix `001`. The table below gives the six account numbers. They follow from R9 and from nothing else, so they are the same in every bank, and a consumer is configured with them. A corporate account is in use and is never closed. Three is enough for CH to show that one corporate customer cannot use another's account, with one to spare. | LG roadmap, item LG3 and closing demo, step 4; [../consumers/mywealth.md](../consumers/mywealth.md), section 1 | Tests; live checks |
| R7 | **Ordinary customers.** On the first business date the plan opens as many as the input's customers. On each later business date it opens a number of them drawn from 0 to the greater of 1 and the fiftieth part of the input's customers, as a whole number: from 0 to 2 for the default bank. Each is a person with a given name and a family name, each drawn from a list of 40 names in the code. No name in a list has a space in it. Two customers may have the same names: the data profile found 6 customers in the default bank with the name of one before them, and 50 in the migration bank, where 7 of them are made to be one person twice ([MG2](mg2-data-profiling-and-the-mapping-spec.md) R14). Every customer, an entity too, has a tax number: an IRD number that passes its check, drawn for the customer ([MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) R7). In a bank with dirty data some customers are a second number of another, and some have no tax number or one that is not clean (MG6 R18 and R19). The plan gives a customer nothing else: no date of birth, no address, no telephone number. | LG roadmap, item LG3 | Tests |
| R8 | **The accounts of an ordinary customer.** The first is on `SNZD`, has the suffix `000`, and is opened with the customer. With one chance in 5 the customer has a second, on `SUSD`, with the suffix `001`, opened from 0 to 13 business dates after the customer. Each of these accounts is unused with one chance in 10, and in use otherwise. An **unused** account has two steps in all: it is opened, and it is closed from 7 to 27 business dates after its opening. An account **in use** has the business of R12 and is never closed. An ordinary customer never has a corporate product, and a corporate customer never a savings product: Fineract does not keep this (LG2), the plan does. For an input with dirty data, a draw gives some of the accounts in use a fate, and the account then has the steps of its fate (MG6 R11 to R17). | LG roadmap, item LG3; LG2 R7 | Tests |
| R9 | **Account numbers.** The customer with the n-th customer number has the n-th serial, counted from `000000`, that gives an account number (LG2 R23). An account's number is made from its customer's serial and its own suffix, by `AccountNumber`. So the base stands for the customer and the suffix counts the customer's accounts. `C000004`, the first ordinary customer, has `99-0001-0000037-000`. `C000008` has `99-0001-0000088-000`: the serial `000007` gives no number. In Fineract the account number is the external id of the savings account (LG2 R24). A bank can have 90,000 customers at most. A plan that would need one more is refused. | LG2 R23 and R24; LG roadmap, section 7 row 3 | Tests |

The corporate accounts (R6):

| Customer | Name | NZD, on `CNZD` | USD, on `CUSD` |
|---|---|---|---|
| `C000001` | `Demo Corporate 1 Limited` | `99-0001-0000002-000` | `99-0001-0000002-001` |
| `C000002` | `Demo Corporate 2 Limited` | `99-0001-0000010-000` | `99-0001-0000010-001` |
| `C000003` | `Demo Corporate 3 Limited` | `99-0001-0000029-000` | `99-0001-0000029-001` |

### The business of a business date

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R10 | **Amounts.** An amount of the plan is a whole number of minor units of its account's currency, greater than zero, and it is drawn as that number. The decimal places come from the currency table (LG2 R2). "From 1.00 to 5,000.00" below is a draw from 100 to 500,000 minor units. | ADR 0004 point 3, as a habit and not as a rule that binds `legacy/` | Tests |
| R11 | **The planned balance** of an account is the sum of the plan's deposits to it less the plan's withdrawals from it, up to the step in hand. **The planned available** is the planned balance less the hold in place. No withdrawal and no hold is greater than the planned available at its step. The generator does not know what interest Fineract posts or what tax it withholds, and it does not work them out: a copy of Fineract's arithmetic would be a second place for it. Interest less the tax on it is never below zero, so Fineract's balance is never below the planned balance, and Fineract refuses no step of a plan for lack of money. On a corporate account, which earns no interest, the two balances are equal. | LG roadmap, principles 4 and 6 | Tests; live checks |
| R12 | **The business of an account in use.** An ordinary account has one deposit on the business date it is opened, from 50.00 to 5,000.00, and on each later business date, with one chance in 5, one transaction. A corporate account has a deposit of 250,000.00 on the first business date, and after it, on that date and on every later one, from 0 to 4 transactions, by a draw. The kind of a transaction is a draw from 0 to 9: 0 to 4 a deposit, 5 to 8 a withdrawal, 9 a hold. A withdrawal with a planned available of zero becomes a deposit. So does a hold when a hold is in place on the account, or when the planned available is below 1.00. The amounts are in the table below. | LG roadmap, item LG3 | Tests |
| R13 | **Holds and releases.** A hold sets an amount aside and moves no money. It is released by a step of its own, from 1 to 7 business dates later, by a draw. On that date the release comes before the account's other business. An account has at most one hold in place. A release names its hold by the hold's reference. On any business date some holds are in place: that is what a migration will find. | LG roadmap, item LG3; glossary, "Hold" | Tests |
| R14 | **Closing.** An unused account is closed by a step on its closing date (R8). It never held money, so its balance is zero. No other account is closed, and no customer is. In a bank with dirty data some accounts in use are paid out and closed too (MG6 R13). | LG roadmap, item LG3 | Tests |
| R15 | **Clean business only.** This rule is for an input without dirty data. For one with dirty data, MG6 R9 says in what it gives way. Every step of the plan of `D` is dated `D`: what is opened is opened on `D`, and a transaction has `D` as its value date. The plan has no step that undoes or reverses anything, none dated before `D`, no transfer between two accounts (LG2 R10), no fee, and no posting of interest: that is LG4's. Money comes into a corporate account as a plain deposit and leaves it as a plain withdrawal. | LG roadmap, principle 6 and item LG3 | Tests |

The amounts of R12. A withdrawal and a hold are drawn up to the lesser of the two figures.

| | Ordinary account | Corporate account |
|---|---|---|
| A deposit, after the first | 1.00 to 5,000.00 | 100.00 to 50,000.00 |
| A withdrawal | 0.01 to the planned available or 2,000.00 | 0.01 to the planned available or 50,000.00 |
| A hold | 1.00 to the planned available or 500.00 | 1.00 to the planned available or 10,000.00 |

### The plan

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R16 | **The order of a plan.** First the steps that open customers, in the order of their customer numbers. Then, for each account that has a step on `D`, in the order of the account numbers, that account's steps: its opening, if it is opened on `D`; then its release, if one is due; then its transactions, in the order they were drawn; then its closing, if it is closed on `D`. Last the steps that give the customers opened on `D` their tax numbers, in the order of the customer numbers (MG6 R8). So all steps of one account stand together, and the plan is carried out one account at a time. To know the planned balances and the holds in place, the generator works out every business date from the first to `D` again, in memory. | LG roadmap, item LG3 | Tests |
| R17 | **The generator reference** of a step is `GEN-<yyyyMMdd>-<nnnnn>`: the date `D`, and the number of the step in the plan of `D`, from `00001`. No two steps of a bank have the same one. A plan with more than 99,999 steps is refused. A deposit, a withdrawal, a hold and a release each carry their reference into Fineract, as the external id of the transaction they make. A customer and an account carry their own number there (R5, R9). A step that gives a tax number has a reference and carries it nowhere (MG6 R8). External ids that begin with `GEN-` are the generator's: nothing else that writes to Fineract may make one. | LG roadmap, item LG3 | Tests |
| R18 | **The text of a plan** has one line for each step, in order. A line ends with a line feed, and its fields are separated by one space, in the forms of the table below. An amount is written with the decimal places of its currency, with a point, and with no sign for thousands. MG6 R20 adds the forms of the steps of dirty data, and the word `dated` and a date at the end of the line of a step that carries a date of its own. The text holds everything of a plan, and nothing that differs between two machines. | LG roadmap, section 7 row 3 | Tests |
| R19 | **The same bank.** The same input gives the same text for the plan of every business date, on every machine and under every version of the runtime. The tooling's tests hold the SHA-256 of the texts of the default bank's first 60 business dates, one after the other. A change to the code that moves this figure changes the baseline. It is made on purpose, in the commit that also changes the figure in the test. The tax numbers of MG6 R8 changed it once. What is the same of Fineract after two builds follows from this: the customer numbers, the account numbers and the references it holds, with their amounts and dates. Fineract's own ids are not the same (LG roadmap, section 7 row 3). | LG roadmap, section 7 row 3 and principle 3 | Tests |

The lines of a plan (R18):

| Step | Line |
|---|---|
| Opens an entity | `GEN-20261101-00001 open-customer C000001 entity Demo Corporate 1 Limited` |
| Opens a person | `GEN-20261101-00004 open-customer C000004 person <given name> <family name>` |
| Opens an account | `GEN-20261101-00104 open-account 99-0001-0000002-000 C000001 CNZD` |
| Deposit | `GEN-20261101-00105 deposit 99-0001-0000002-000 250000.00 NZD` |
| Withdrawal | `GEN-20261102-00007 withdrawal 99-0001-0000002-000 1234.56 NZD` |
| Hold | `GEN-20261102-00008 hold 99-0001-0000002-000 500.00 NZD` |
| Release | `GEN-20261105-00003 release 99-0001-0000002-000 GEN-20261102-00008` |
| Closing | `GEN-20261120-00021 close 99-0001-0000037-000` |
| Gives a tax number (MG6 R8) | `GEN-20261101-00329 tax-number C000001 <the tax number, to the end of the line>` |

The lines of steps 1, 104 and 105 above are lines of the default bank: its plan of the first business date opens 103 customers, so the first account is opened by step 104, and its first deposit is step 105. The line of step 4 is one too, with the two names the draws give. The others show the form only.

### `plan`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R20 | **The verb `plan`.** `dotnet run --project legacy/src/Tooling -- plan <business date>` writes the text of the default bank's plan of that date to standard output, and exits with `0`. With input words after the date it writes the plan of the bank they name (MG6 R3). The date is written `yyyy-MM-dd`. It asks nothing of Docker and of Fineract, and reads no password store. A parallel run keeps the text of the plan of each of its dates as a file, and the migration tool books the same business from it in the new core ([MG8](mg8-the-parallel-run.md) R13 and R17): the forms of R18 and of MG6 R20 are read there by a reader that shares no code with this one. With no date, with a date in another form, with a date before the first business date of the bank, and with a word that is no input word, it exits with `2`, as LG1 R19 says. | LG roadmap, item LG3: "The plan is made without Fineract" | Tests |

### `book`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R21 | **The verb `book`** carries out the plan of Fineract's business date, of the default bank or of the bank that its input words name (MG6 R3): `dotnet run --project legacy/src/Tooling -- book`. Its exit codes and its two outputs are those of LG1 R19, and it uses the client as LG1 R15 says. It does not start Fineract, makes no password, loads no reference data and moves no business date. When Fineract cannot be reached, or the password store has no `api` password, it fails and says that `start` comes first. Booking a business date is one operation of the tooling, which the verb calls, so that the command of LG4 can call it for each business date. | LG roadmap, items LG3 and LG4 | Tests |
| R22 | **What `book` reads first.** `GET /businessdate`, for the business date `D`. `GET /savingsproducts`, for Fineract's ids of the four products, each found by its `shortName`. `GET /paymenttypes`, for the id of the payment type named `Money Transfer`, which Fineract's image brings and which Fineract asks for with every deposit and withdrawal. `GET /codes/name/Customer%20Identifier/codevalues`, for the id of the type `IRD number` (MG6 R22). `book` is refused, and writes nothing, when Fineract has no business date, when `D` is before the first business date, and when a product, the payment type or the type of a tax number is missing. It says which, and for a product and for the type of a tax number that `load` comes first. No id of Fineract is written anywhere (LG2 R1). | ADR 0003 point 18; LG2 R1 | Tests |
| R23 | **The business date before.** A plan relies on every plan before it: its accounts are open, and its withdrawals are covered. So when `D` is not the first business date, `book` first takes the latest earlier business date whose plan has a step, and looks for the last step of that plan, by the look of R25 for its kind, with that plan's date. When that step is not as planned, `book` is refused: it names that business date and writes nothing. Each `book` checks the date before it, so a bank that `book` built has no business date left out. | LG roadmap, principle 2 | Tests |
| R24 | **One request at a time.** `book` carries out the steps in the order of the plan. It sends one request, waits for its end, and only then sends the next: no two requests are under way at once. Fineract refuses concurrent writes to one account with a conflict, and an order that is always the same keeps a run that stopped easy to take up again (R28). | LG roadmap, item LG3 | Tests |
| R25 | **Looking before writing.** Before `book` sends anything for a step it looks whether Fineract holds the step, as the first table below says. A step that is as planned is sent nothing. A step that is missing is carried out (R26). A look sees only what the plan names: a transaction of `D` that carries no reference of the plan, such as the interest Fineract posted, is not looked at. A dated step is looked for by its own date, and not by `D` (MG6 R23). The looks at the steps of dirty data are in the tables of MG6 R22. | LG roadmap, item LG3: "Safe to repeat"; LG2 R17 | Tests |
| R26 | **Carrying out a step** takes the requests of the second table below, with the bodies under "Routes and wire shapes". Every date `book` sends is `D`, but for a dated step, for which it is the step's own date (MG6 R23). The requests of the steps of dirty data are in the tables of MG6 R22. An amount is sent as a JSON number written from a decimal in the invariant culture, with the decimal places of its currency, and a date as `yyyy-MM-dd` text with `dateFormat` and `locale` beside it (LG2 R18). An amount in an answer is read as a decimal from its text, exactly: `250000.000000` is 250,000.00. | LG1 R18; LG2 R18 | Tests |
| R27 | **A different Fineract is refused.** At the first step that is different, `book` stops and exits with `1`. It reports the step by its reference and its kind, the customer number or account number, the field, what the plan gives and what Fineract holds. It sends nothing more. It never changes, undoes or reverses what Fineract holds. What it booked before that step stays, and is as planned. The bank is rebuilt, not kept: the way on is `remove`, `start`, `load` and the business dates again. | LG roadmap, principle 2; LG2 R13 | Tests |
| R28 | **A run that stops.** A refusal or a failure of a request of R26 stops `book`. It exits with `1` and names the step by its reference and, for a refusal, Fineract's error codes. It does not try again (LG1 R18), and a conflict is a refusal like any other. What it booked stays. Because of R24 the steps Fineract holds are then the beginning of the plan, and at most one step is in doubt: the one whose answer did not come. The next `book` looks, finds each step that is there as planned, the one in doubt among them or not, and goes on with the rest. | LG roadmap, item LG3: "Safe to repeat" | Tests |
| R29 | **A second `book` changes nothing.** On a Fineract that holds every step of the plan of `D`, `book` sends no request but the reads of R22, R23 and R25, and writes that nothing was changed. | LG roadmap, item LG3 | Tests; by hand |
| R30 | **No `Idempotency-Key`.** Fineract keeps the first response under such a key, a refusal as well as an answer, and gives it again without looking at the request. A step that was refused once could then never be booked under its reference, though the reason had gone (seen, below). The look is the guard, and behind it stand Fineract's own: it keeps the external id of a customer, of a savings account and of a savings transaction unique, and it refuses to approve, activate, close or release what is not in the state for it. Two `book`s at the same time are not guarded against. | LG1, "LG1 leaves these to later items"; ADR 0005, "What is left open" | Tests |
| R31 | **Output, time and chance.** `book` writes one line for each step it carried out: the step's line of R18. It writes no password (LG1 R14). It reads no clock but for the client's time limit, and draws no random number: the plan has only draws (R3). | LG1 R19 and R21; LG roadmap, principle 3 | Tests; review |

The look of each kind of step (R25). A field of Fineract's answer is named as Fineract names it.

| Step | The look | Missing when | As planned when |
|---|---|---|---|
| Opens a customer | `GET /clients/external-id/{customer number}` | The refusal `error.msg.resource.not.found`. | `legalForm.id` is 1 for a person and 2 for an entity; `firstname` and `lastname`, or `fullname`, are the plan's; `active` is true; `activationDate` is `D`; `officeId` is 1. |
| Opens an account | `GET /savingsaccounts/external-id/{account number}` | The same refusal. | `clientId` is Fineract's id of the plan's customer; `savingsProductId` is the id of the plan's product; `status.id` is 300, active. With `status.id` 100 or 200 and the other two fields right, the step is missing in part: the account was opened and not yet approved, or not yet activated. |
| Deposit, withdrawal, hold, release | One read for all such steps of one account on `D`: `GET /savingsaccounts/external-id/{account number}/transactions/search`, with `fromDate` and `toDate` both `D` and a `limit` of 200. It is not made for an account that this run has just found missing and opened. | No entry of the answer has the step's reference as its `externalId`. | An entry has it, with the `transactionType.code` of the step's kind, an `amount` equal to the plan's, and `reversed` false. |
| Closing | `GET /savingsaccounts/external-id/{account number}` | `status.id` is 300. | `status.id` is 600, closed, and `timeline.closedOnDate` is `D`. |
| Gives a tax number | `GET /clients/{id}/identifiers` (MG6 R22) | No entry has the `documentType.name` `IRD number`. | One has it, and its `documentKey` is the step's text. |

A step that is neither missing nor as planned is different. So is every transaction step of an account whose search answers a `total` greater than the number of entries it gives: a plan has no account with 200 transactions on one date. When the read of an account that the plan opened on an earlier date is the refusal `error.msg.resource.not.found`, an earlier business date was not booked: `book` stops and says so. Fineract's id of a customer comes from the look at the customer or from the answer that created it. For an account opened on a later date than its customer, `book` reads the customer first, by `GET /clients/external-id/{customer number}`.

The requests of each kind of step (R26). Paths are below `/savingsaccounts/external-id/{account number}`, except the first two and the last.

| Step | Requests, in order |
|---|---|
| Opens a customer | `POST /clients`, which creates the customer and makes it active in one request. |
| Opens an account | `POST /savingsaccounts`; then `POST ?command=approve`; then `POST ?command=activate`. A step that is missing in part gets only the requests it still lacks. |
| Deposit | `POST /transactions?command=deposit` |
| Withdrawal | `POST /transactions?command=withdrawal` |
| Hold | `POST /transactions?command=holdAmount` |
| Release | `POST /transactions/external-id/{the hold's reference}?command=releaseAmount` |
| Closing | `POST ?command=close` |
| Gives a tax number | `POST /clients/{id}/identifiers` (MG6 R22) |

### Size and time

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R32 | **How long booking takes.** The plan of the default bank has 431 steps on the first business date (103 customers, 108 accounts, their business, and since MG6 103 tax numbers; it had 328 without them) and from 23 to 63 on a later one, 45 on average over the first six weeks. Fineract sets the speed. While this spec was written, on a Fineract whose reference data and business date were put there by hand, a write took 70 to 110 milliseconds and a look 25 to 45, and a write to an account grew slower with the account's history, to about 330 milliseconds after 600 transactions. When LG3 was built, on a Fineract that `start` had built and `load` had loaded, on the same machine, every request with a credential took 110 to 190 milliseconds, and the health route, which needs none, 12. Why was not looked into. So `book` took 2 minutes 14 seconds for the first business date and 8 to 12 seconds for a later one of 23 to 34 steps, and six weeks of business dates would take about ten minutes. With the two minutes of a first `start`, that is more than the roadmap's ten minutes for a whole rebuild. LG4 fixed the stretch and the whole from these figures (LG4 R17 and R21). They are expected, not tested: they are measured by hand (see the test list), and written into `legacy/README.md`. If booking a later business date takes more than 0.7 seconds for a step, the size or the rates of R12 change, by a change to these rules. That is twice the 0.35 seconds seen over thirty later business dates while the LG4 spec was written (LG4 R21). Until LG4 was accepted the limit counted by the date, at 16 seconds, twice the figure this rule first gave. A date of 46 steps or more passes that at the speed this rule gives, and ten of those thirty dates did, so the limit counts by the step. | LG roadmap, section 7 row 12 | By hand |

### Live checks and documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R33 | **Live checks.** The live checks of LG3 are run as LG1 R4 says, against a Fineract in which `book` has booked every business date up to the one Fineract has. They write nothing. They show that the real Fineract holds what the plan says, and that it answers in the shapes the canned responses have. | LG roadmap, principle 7; LG1 R4 | Live checks |
| R34 | **Documents.** `legacy/README.md` says: what the generator is and that the same input gives the same bank; what `plan` and `book` do, that `book` comes after `load` and books the business date Fineract has, and what to do when it stops or refuses; the default bank; the three corporate customers and their six account numbers; that a customer is found in Fineract by its customer number and a transaction by its reference; and how long `book` was seen to take. LG1 R19 and LG1 R33 name `plan` and `book` among the verbs. | LG roadmap, item LG3 | Review |

What this spec takes from Fineract as seen. Everything below was seen on 2026-12-20, on the pinned image, through its API, on a Fineract started for the purpose and thrown away. It held the reference data of LG2, put there by hand with the bodies of the LG2 spec, and its business date was set and moved by hand, by `POST /businessdate`. Each observation that a rule relies on is named here for LG6 to verify (LG roadmap, section 8).

- **A customer** (R5, R7, R25). `POST /clients` with `active` true created a customer and made it active in one request. It took a person with a first and a last name, and an entity with a full name and nothing more. Two persons of the same names were both created. A second customer with an external id in use was refused, with the status `403` and the error code `error.msg.client.duplicate.externalId`. An activation date later than the business date was refused. A customer is found by its external id, and one that does not exist is the refusal `error.msg.resource.not.found`, with the status `404`.
- **An account** (R25, R26). It takes three requests to open one: it is created "submitted and pending approval" (`status.id` 100), then approved (200), then activated (300). To approve an account twice, or to activate one that is not approved, was refused with the status `400`. Every command on an account, and every transaction, has a route that names the account by its external id, so the tooling needs no id of an account.
- **A deposit and a withdrawal** (R22, R26). Both were refused without a `paymentTypeId`. The image brings a payment type `Money Transfer`, with the id 1. A transaction got the date it was sent as its value date (`date`), and the business date as `submittedOnDate`. A date later than the business date was refused. Under cash accounting a withdrawal was booked as a debit of Customer deposits and a credit of Settlement, the reverse of a deposit: LG2 left this for LG3 to see.
- **The external id of a transaction** (R17, R30). It is unique among all savings transactions of all accounts, a hold and a release included. A second transaction with one in use was refused, with the status `403` and the error code `error.msg.data.integrity.issue`, the code of any broken constraint. The text beside it repeats the database's own message.
- **Lack of money** (R11). A withdrawal greater than the balance was refused with the status `403`, the error code `validation.msg.domain.rule.violation` at the top, and `error.msg.savingsaccount.transaction.insufficient.account.balance` in `errors`. So was a withdrawal that the balance covered and the available balance, with a hold in place, did not.
- **A hold and its release** (R13). A hold needs a `reasonForBlock`, and takes an external id. It is listed among the account's transactions as "Amount on hold". The account's `accountBalance` stayed, and its `availableBalance` fell by the amount. A release is made on the hold, which the route names by the hold's external id. It added a transaction "Release Amount", which took an external id of its own and was dated the business date, and the hold then named it in `releaseTransactionId`. A second release was refused. Neither a hold nor a release made a journal entry.
- **The search of an account's transactions** (R25). With `fromDate` and `toDate` it gave the transactions with a value date in that range: deposits, withdrawals, holds, releases, interest postings and withheld tax, each with its `externalId` when it has one, and their number in `total`. Without a `limit` its page had room for 50 entries. For an account that does not exist it was the refusal `error.msg.resource.not.found`.
- **An `Idempotency-Key` remembers a refusal** (R30). A withdrawal sent with a key was refused for lack of money. After a deposit that covered it, the same request with the same key was answered with the same refusal and the header `x-served-from-cache: true`, and nothing was booked. The same request without the key was booked.
- **Closing** (R8, R14). An account that never held money was closed by `close`. An account with a balance was refused, with `validation.msg.savingsaccount.close.results.in.balance.not.zero`. An account on `SNZD` that held 5,000.00 for four business dates and was then emptied was closed, and Fineract went on showing 2.00 of interest earned and not posted on the closed account. `postInterest` on it afterwards answered with the status `200` and posted nothing. `close` with `withdrawBalance` paid out the balance and left the interest in the same way. So an account that earned interest cannot be closed cleanly by `close` alone, and the plan closes only accounts that never held money. A transaction command `postInterestAsOn` was seen, once, to post an account's interest up to a date it was given and to withhold the tax: the item that wants a closed account with a history starts there.
- **Ids.** A request that was refused used up an id, of a customer and of a transaction alike: Fineract's ids have gaps, and R5 and R19 promise nothing about them.

What these rules do not see:

- **What the plan does not name.** A look finds the steps of the plan and nothing beyond them: a customer, an account or a transaction that something else put into Fineract is not seen. Once anything but the tooling has written to Fineract it is not the baseline (principle 2).
- **A step that was changed after it was booked.** `book` looks at the steps of `D` and at the last step of the business date before. A transaction of an earlier date that a hand has since undone is not found by it.
- **A business date that is moved back.** Fineract allows it. `book` then books the plan of the earlier date again and finds every step as planned.
- **Two `book`s at once** (R30).
- **Whether a name is a real person's.** The two lists hold common names, and every pairing is by chance. The corporate names say that they are for show.
- **What a statement would show.** A transaction of the generator has no counterparty and no reference text. What the channel layer makes of the history before it existed is for CH2.
- **A customer without an account in use.** A customer whose only account is unused is left with a closed account. That is ordinary. The data profile found 7 such customers in the default bank and 27 in the migration bank, and a migration leaves them out ([MG2](mg2-data-profiling-and-the-mapping-spec.md) R14 and `CR8`).
- **The interest that is running.** The planned balance knows no interest (R11). What Fineract has posted is read from Fineract, by the control report (LG5).
- **The speed on another machine**, and the time of a bank larger than the default one (R32).

## Domain types

All in `Tooling`, and all the tooling's own.

| Type | What it is | What it keeps |
|---|---|---|
| `BankInput` | The seed, the first business date, the customers, and whether the bank has dirty data (R1). | It exists only with values inside the limits of R1. Two with the same values are equal. The default bank is one value of it, written once (R2), and the migration bank another (MG6 R2). |
| A draw | The seed and a name, and the number they give (R3). | The same seed and name always give the same number. A draw from a to b is never outside them, and is refused when a is above b. |
| A customer of the plan | Its customer number, whether it is a person or an entity, its names, and the business date it is opened on (R5 to R7). | A person has a given name and a family name, an entity one name. A customer number has the form of R5. |
| An account of the plan | Its account number, its customer, its product, the business date it is opened on, and whether it is in use (R8, R9). | Its number is made from its customer's serial. Its product is one the customer may have. Only an unused account has a closing date. |
| An amount of the plan | A whole number of minor units, and a currency of the currency table (R10). | It is greater than zero. Its text has the decimal places of its currency, and reading that text gives the same amount back. |
| A step | Its kind, its reference, and what its kind needs: a customer, or an account with a product, an amount, or the reference of a hold (R16 to R18). | Its line of text is the form of R18 for its kind. |
| The plan of a business date | The ordered steps of that date (R16). | The order of R16. References that count from `00001` with none left out. No withdrawal or hold above the planned available (R11). At most 99,999 steps. |
| The state of a step | As planned, missing, missing in part for an account, or different (R25); for a different step the field, with what the plan gives and what Fineract holds. | A step has exactly one state. |

## Routes and wire shapes

These are Fineract's routes and shapes, not the bank's. They are what Fineract 1.16.1 sent on 2026-12-20, and the canned responses of `Tooling.Tests` are made from them. Paths are below the base address of LG1 R9. An error body has the shape LG1 gives. Every write below was answered with the status `200`.

What `book` reads:

| Request | Body of the answer, as far as `book` reads it |
|---|---|
| `GET /businessdate` | `[{"description":"Business Date","type":"BUSINESS_DATE","date":[2026,11,1]},{"description":"Close of Business Date","type":"COB_DATE","date":[2026,10,31]}]`. With no business date set, `[]`. |
| `GET /savingsproducts` | An array. An entry has `id` and `shortName` (LG2). |
| `GET /paymenttypes` | `[{"id":1,"name":"Money Transfer","description":"Money Transfer","isCashPayment":false,"position":1,"isSystemDefined":false}, …]` |
| `GET /clients/external-id/{customer number}` | One customer, shown below. |
| `GET /savingsaccounts/external-id/{account number}` | One account, shown below. |
| `GET /savingsaccounts/external-id/{account number}/transactions/search?fromDate=2026-11-01&toDate=2026-11-01&dateFormat=yyyy-MM-dd&locale=en&limit=200` | `{"total":2,"content":[ … ],"pageable":{ … }}`. An entry of `content` is shown below. |

What `book` writes (R26):

| Request | Body sent | Body of the answer |
|---|---|---|
| `POST /clients`, a person | `{"officeId":1,"legalFormId":1,"firstname":"…","lastname":"…","externalId":"C000004","active":true,"activationDate":"2026-11-01","submittedOnDate":"2026-11-01","dateFormat":"yyyy-MM-dd","locale":"en"}` | `{"officeId":1,"clientId":1,"resourceId":1,"resourceExternalId":"C000004"}` |
| `POST /clients`, an entity | The same, with `"legalFormId":2` and `"fullname":"Demo Corporate 1 Limited"` in place of the two names. | The same shape. |
| `POST /savingsaccounts` | `{"clientId":1,"productId":1,"externalId":"99-0001-0000037-000","submittedOnDate":"2026-11-01","dateFormat":"yyyy-MM-dd","locale":"en"}` | `{"officeId":1,"clientId":1,"savingsId":1,"resourceId":1,"gsimId":0}` |
| `POST /savingsaccounts/external-id/{account number}?command=approve` | `{"approvedOnDate":"2026-11-01","dateFormat":"yyyy-MM-dd","locale":"en"}` | An object with `savingsId` and `changes`. |
| `POST …?command=activate` | `{"activatedOnDate":"2026-11-01","dateFormat":"yyyy-MM-dd","locale":"en"}` | The same shape. |
| `POST …/transactions?command=deposit`, and `withdrawal` | `{"transactionDate":"2026-11-01","transactionAmount":250000.00,"paymentTypeId":1,"externalId":"GEN-20261101-00105","dateFormat":"yyyy-MM-dd","locale":"en"}` | `{"officeId":1,"clientId":1,"savingsId":1,"resourceId":1,"changes":{"paymentTypeId":1}}` |
| `POST …/transactions?command=holdAmount` | `{"transactionDate":"2026-11-02","transactionAmount":500.00,"reasonForBlock":"GEN-20261102-00008","externalId":"GEN-20261102-00008","dateFormat":"yyyy-MM-dd","locale":"en"}` | `{"officeId":1,"clientId":1,"savingsId":1,"resourceId":5}` |
| `POST …/transactions/external-id/GEN-20261102-00008?command=releaseAmount` | `{"externalId":"GEN-20261105-00003","transactionDate":"2026-11-05","dateFormat":"yyyy-MM-dd","locale":"en"}` | `{"officeId":1,"clientId":1,"savingsId":1,"resourceId":7}` |
| `POST …?command=close` | `{"closedOnDate":"2026-11-20","dateFormat":"yyyy-MM-dd","locale":"en"}` | An object with `savingsId` and `changes`. |

A customer, as `GET /clients/external-id/{customer number}` gives it, with the fields R25 compares. An entity has `fullname` in place of the two names, and `legalForm.id` 2:

```json
{
  "id": 1, "accountNo": "000000001", "externalId": "C000004",
  "status": { "id": 300, "code": "clientStatusType.active", "value": "Active" },
  "active": true, "activationDate": [2026, 11, 1],
  "firstname": "…", "lastname": "…", "displayName": "… …",
  "officeId": 1, "officeName": "Head Office",
  "legalForm": { "id": 1, "code": "legalFormType.person", "value": "Person" }
}
```

An account, as `GET /savingsaccounts/external-id/{account number}` gives it, with the fields R25 compares. `timeline` gets `approvedOnDate`, `activatedOnDate` and `closedOnDate` as the account goes on:

```json
{
  "id": 1, "accountNo": "000000001", "externalId": "99-0001-0000037-000",
  "clientId": 1, "savingsProductId": 1, "savingsProductName": "Savings account (NZD)",
  "status": { "id": 300, "code": "savingsAccountStatusType.active", "value": "Active", "active": true, "closed": false },
  "timeline": { "submittedOnDate": [2026, 11, 1], "approvedOnDate": [2026, 11, 1], "activatedOnDate": [2026, 11, 1] },
  "currency": { "code": "NZD", "name": "New Zealand Dollar", "decimalPlaces": 2 },
  "summary": { "accountBalance": 1200.0, "availableBalance": 1000.0, "interestNotPosted": 0.12 }
}
```

An entry of the search. An amount has six decimal places. The four kinds have the codes `savingsAccountTransactionType.deposit`, `.withdrawal`, `.onHold` and `.release`:

```json
{
  "id": 4,
  "transactionType": { "id": 2, "code": "savingsAccountTransactionType.withdrawal", "value": "Withdrawal" },
  "entryType": "DEBIT", "accountId": 1, "externalId": "GEN-20261101-00002",
  "date": [2026, 11, 1], "submittedOnDate": [2026, 11, 1],
  "amount": 34.560000, "runningBalance": 1200.000000,
  "reversed": false, "releaseTransactionId": 0
}
```

Refusals the tests use:

| Request | Status | Error code |
|---|---|---|
| `GET /clients/external-id/{customer number}` for a number no customer has | `404` | `error.msg.resource.not.found` |
| `GET /savingsaccounts/external-id/{account number}`, and the search, for a number no account has | `404` | `error.msg.resource.not.found` |
| `POST /clients` with an external id in use | `403` | `error.msg.client.duplicate.externalId` |
| `POST /savingsaccounts` with an external id in use | `403` | `error.msg.savingsaccount.unknown.data.integrity.issue` |
| A transaction with an external id in use | `403` | `error.msg.data.integrity.issue` |
| A withdrawal that the available balance does not cover | `403` | `validation.msg.domain.rule.violation`, with the entry `error.msg.savingsaccount.transaction.insufficient.account.balance` |
| `approve` of an account that is approved | `400` | `validation.msg.validation.errors.exist`, with the entry `validation.msg.savingsaccount.approval.not.in.submittedandpendingapproval.state` |
| A conflict of two writes to one account, as the informal check before the roadmap saw it | `409` | `error.msg.platform.service.query.conflict` |

## Test list

All tests are in `Tooling.Tests`, and are written as LG1's and LG2's are: a handler in place of the network that records every request, and no real Docker.

A test of `book` gives the handler a **stand-in for Fineract that holds a bank**. It holds a business date, the four products and the payment type, and the customers, accounts and transactions it was given. It answers every read of this spec in the shape under "Routes and wire shapes", from what it holds, and every write as Fineract 1.16.1 did, and it then holds what the write made. A test fills it by giving it the plans of business dates, or the first steps of one: it then holds them as Fineract would after `book`. A test may change one thing it holds, and may make one write end in a refusal or in no response, with or without the write taking effect. It counts how many requests are under way at once.

Tests of the plan need no handler. Unless a test says otherwise, "the banks" are the default bank and the input that differs from it in the seed `2` alone, each over its first 60 business dates.

### R3, R4 A draw

- The four values under the rules, and what the first of them gives from 0 to 9, from 1 to 6, from 100 to 500000, and for one chance in 5.
- The same seed and name give the same value twice. Another name gives another value, and so does another seed.
- A draw from 3 to 3 is 3. A draw from 5 to 4 is refused.
- Ten thousand draws from 0 to 9, with names that differ in a number, give each of the ten at least 800 times.

### R1, R2 The input

- The default bank has the seed 1, the first business date 2026-11-01 and 100 customers.
- A seed below zero, a first business date of 2008-12-31, and customers of 0 and of 20,001 each give no input.
- The plan of a business date before the first is refused.

### R5 to R9 Customers and accounts

- The plan of the first business date of the default bank opens 103 customers, `C000001` to `C000103`, in that order, and the first three are the entities of R6 with their names.
- The six corporate accounts have the numbers and the products of R6's table, and are opened on the first business date. The same holds with the seed 2, with 1 customer, and with 2,000 customers.
- `C000004` has `99-0001-0000037-000` on `SNZD`, and `C000008` has `99-0001-0000088-000`.
- For the banks: every account number is read back by `AccountNumber` as itself; none is given twice; two accounts have the same base exactly when they have the same customer; an account with the suffix `000` is on `SNZD` or `CNZD` and one with `001` on `SUSD` or `CUSD`; and no other suffix occurs.
- For the banks: every ordinary customer is a person whose two names are in the lists and have no space; no entity has a savings product, and no person a corporate one.
- For the banks: the customer numbers go on without a gap from one business date to the next, and each later date opens from 0 to 2 customers. All three numbers occur.
- In a bank of 2,000 customers over 60 business dates: between 15 and 25 in a hundred ordinary customers have an account on `SUSD`, opened from 0 to 13 business dates after the customer, and every one of those 14 distances occurs; between 7 and 13 in a hundred ordinary accounts are unused; and each later date opens from 0 to 40 customers.
- A plan that needs a 90,001st customer is refused. The test makes the case through the type, not through 90,001 customers.

### R10 to R15 The business of a business date

For the banks, by going through the plans in order and keeping each account's planned balance and hold:

- Every amount is greater than zero and has two decimal places.
- Every ordinary account in use has, on the business date it is opened and after its opening, exactly one step: a deposit from 50.00 to 5,000.00.
- Every corporate account has, after its opening, a deposit of 250,000.00, and then at most four more transactions on that date and on each later date. Dates with none and dates with four both occur.
- An ordinary account in use has at most one transaction on a later business date, and at most one release beside it.
- Before every withdrawal and every hold, the planned available is not below its amount. No planned balance and no planned available is ever below zero.
- Every amount is inside the range that R12's table gives its kind and its account.
- No account has two holds in place. Every release names a hold of its own account that was made from 1 to 7 business dates before and was not released, and stands before the account's other steps of that date. Every hold older than 7 business dates has been released.
- An unused account has two steps in all: its opening, and its closing from 7 to 27 business dates later, unless the 60 dates end before it. No account in use is closed, and no account has a step after its closing.
- Deposits, withdrawals, holds, releases and closings all occur, on ordinary and on corporate accounts, except that no corporate account is closed.
- A drawn withdrawal on an account whose planned available is zero is planned as a deposit. So is a drawn hold on an account with a hold in place, and one on an account whose planned available is below 1.00. The test gives each case to the code that chooses the kind.

### R16 to R19 The plan

- For the banks: the steps that open customers come first, in the order of their numbers; then the accounts, in the order of their numbers, each with all of its steps together; an opening is an account's first step and a release its first of the date.
- For the banks: the references of a plan count from `00001` with none left out, carry the plan's date, and none occurs in two plans.
- The lines of a plan are in the forms of R18's table. The first, the 104th and the 105th line of the default bank's first plan are the three the table gives for those steps, and its fourth line begins `GEN-20261101-00004 open-customer C000004 person `.
- An amount of 250,000.00 is written `250000.00`, and one cent `0.01`.
- The plan of the 30th business date, made alone, has the same text as the 30th of the plans made one after the other.
- The text of every plan of the default bank is the same when it is made twice. With the seed 2 the first plan's text differs from the default bank's, and still opens the six corporate accounts with the same numbers.
- The SHA-256 of the texts of the default bank's first 60 plans is the figure the test holds (R19).
- A plan of 100,000 steps is refused. The test makes the case through the type.

### R20 `plan`

- `plan 2026-11-01` exits with `0`, and what it wrote is the text of that plan. Nothing was asked of Docker, the handler was sent no request, and no password store was read or made.
- `plan`, `plan 2026-10-31`, `plan 1/11/2026` and `plan 2026-11-01 extra` each exit with `2`, and the usage they write names `plan` and `book`.

### R21, R22, R24 to R26, R31 Booking a business date

- **The first business date.** The stand-in holds the reference data and the business date 2026-11-01, and no customer. The handler saw, in this order: the three reads of R22; for each customer of the plan, in order, the read of the customer and `POST /clients`; for each account, in order, the read of the account, `POST /savingsaccounts`, `approve` and `activate`, and then its deposits. It saw no search. The command exits with `0`, and what it wrote is the text of the plan.
- Each body sent is the one under "Routes and wire shapes" for its step, with the plan's numbers, names, amounts and references, and with `2026-11-01` for every date.
- The stand-in answers with ids of its own for the products, the payment type and the customers, none of them 1 to 4. Each `POST /savingsaccounts` names the id its customer was answered with and the id of its product, and each deposit the id of the payment type.
- **A later business date.** The stand-in holds the plan of 2026-11-01 and the business date 2026-11-02. After the three reads the handler saw the look for the last step of the plan of 2026-11-01, with the date 2026-11-01; then, for each account with a transaction step, one search with both dates 2026-11-02, and after it that account's writes in the order of the plan.
- **An account opened after its customer.** The stand-in holds every plan before a business date on which an account on `SUSD` is opened for a customer of an earlier date. The handler saw the read of that customer, the read of the account, and the three requests that open it, with the customer's id from the read.
- **A release and a closing.** On a business date with a release, the handler saw one `POST` to the route of the hold's reference, with the release's reference in its body. On one with a closing, the read of the account and `POST ?command=close`.
- No two requests were under way at once, in any test of `book`.
- With `book extra`, the command exits with `2`.
- When the handler fails to connect, `book` exits with `1` and names `start`. When the password store has no `api` password, the same, and no store was made or changed. When Fineract answers `401`, `book` exits with `1`.
- Nothing the command wrote, in any test of `book`, holds the password the client was given.

### R22, R23 What `book` refuses before it books

Each exits with `1`, says why, and the handler was sent no request that is not a `GET`.

- Fineract has no business date: the answer is `[]`.
- The business date is 2026-10-31.
- The product `CUSD` is missing: the report names it and `load`. The payment type `Money Transfer` is missing.
- The business date is 2026-11-03 and the stand-in holds the plan of 2026-11-01 alone: the report names 2026-11-02.
- The business date is 2026-11-02 and the stand-in holds the plan of 2026-11-01 without its last step: the report names 2026-11-01.
- Given plans of which the one before `D` has no step, the step looked for is the last of the plan before that one. The test gives the plans to the code that chooses the step.

### R27 A different Fineract

From a stand-in that holds the plan of the business date, with one thing changed. Each line is one case: the command exits with `1`, names the step's reference and the field named here, and sent no request that is not a `GET` after the look that found it.

- A customer with another family name. A person held as an entity. A customer that is not active. A customer activated on another date.
- An account under another product. An account of another customer. An account that is closed, where the plan opens it.
- A deposit with another amount. A deposit held as a withdrawal. A transaction that is reversed.
- A search that answers a `total` of 201 with 200 entries.
- An account that is active with money on it, where the plan closes it, is not different: it is missing, the close is sent, and Fineract's refusal stops the run (R28).
- The steps before the different one, when they were missing, were carried out and are held.
- An amount held as `250000.000000` is as planned for 250,000.00, and `250000.010000` is different.

### R28 to R30 A run that stops, and a second run

- **A second `book`.** From a stand-in that holds the plan: the handler was sent no request that is not a `GET`, the command wrote that nothing was changed, and exits with `0`.
- **Partly booked.** The stand-in holds the first steps of the plan, up to the middle of one account's transactions: the handler saw writes for the remaining steps only, in the order of the plan.
- **An account opened in part.** The stand-in holds one account as submitted, and another as approved: the handler saw `approve` and `activate` for the first, `activate` alone for the second, and no `POST /savingsaccounts` for either.
- **A refusal.** A withdrawal is refused with `error.msg.savingsaccount.transaction.insufficient.account.balance`: the command exits with `1`, names the step's reference and the error code, and sent no request after it.
- **A conflict.** A deposit is refused with `error.msg.platform.service.query.conflict`: the same, and the deposit was sent once.
- **A lost answer.** A deposit gets no response and took effect: the command exits with `1`. A second run sends no request for that deposit and carries out the steps after it.
- **A request that never arrived.** A deposit gets no response and did not take effect: a second run sends it, once, and then the steps after it.
- After the second run of each of the last two cases, the stand-in holds every step of the plan once.
- No request of any test of `book` carries an `Idempotency-Key`.

### R33 Live checks

They run when `MYBANK_LEGACY_TEST_FINERACT` is set, against a Fineract in which `book` has booked every business date up to the one Fineract has. Each uses the real client. None writes.

- The reads of R22 give a business date that is not before the first, the four products and the payment type.
- The looks of R25, made by the code of `book` for the plan of Fineract's business date, find every step as planned.
- Each of the six corporate accounts is found by its number, is active, and has the product and the currency of R6's table. Its `summary.accountBalance` is its planned balance (R11).
- `GET /clients/external-id/C999999` is a refusal with the status `404` and the error code `error.msg.resource.not.found`. So is the search of the transactions of `99-0001-0000003-000`: the number does not pass the check, so no account can have it.
- Without the variable each is reported as skipped, with a reason that names the variable.

### R32, R34

No automated test. R34 is for review.

R32, and what the tests above cannot show of `book`, is shown by hand, once, on a Fineract that `start` has just built and `load` has loaded, and again by the closing demo of the roadmap. Until LG4 is built, the business date is set and moved by hand, through Fineract's API: `POST /businessdate` with `{"type":"BUSINESS_DATE","date":"2026-11-01","dateFormat":"yyyy-MM-dd","locale":"en"}`.

1. `book`, before a business date is set, exits with `1` and says that Fineract has none.
2. `plan 2026-11-01`, run twice, writes the same text, of 431 lines (328 before MG6 R8).
3. With the business date 2026-11-01, `book` exits with `0` and writes that text. The time it takes is noted.
4. A second `book` writes that nothing was changed.
5. With `MYBANK_LEGACY_TEST_FINERACT` set, the live checks of LG1, LG2 and LG3 run and pass.
6. The business date is moved to 2026-11-02. `book` is started and stopped by hand before it ends. A second `book` exits with `0`. No line of `plan 2026-11-02` was written twice by the two runs, and the live checks pass again: Fineract holds every step of that plan once.
7. The business date is moved to 2026-11-03, 2026-11-04 and 2026-11-05, with a `book` after each. The times are noted and written into `legacy/README.md` (R32).
8. Through Fineract's API, by hand: `C000001` has `99-0001-0000002-000` in NZD and `99-0001-0000002-001` in USD, each active, each with the transactions the plans so far give it, and none on a business date whose plan gives it none.
9. The business date is moved to 2026-11-07, which leaves 2026-11-06 out. `book` exits with `1`, names 2026-11-06, and books nothing.
10. `remove`. The Fineract of these steps had its business date moved by hand, so it is not a baseline.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. After every commit but a red one, `dotnet test` passes at the root and in `legacy/`.

1. **A draw, and the input** (R1 to R4). Red, then green.
2. **Customers and accounts** (R5 to R9): who is opened on which business date, with which numbers and products. Red, then green.
3. **The business of a business date** (R10 to R15): deposits, withdrawals, holds, releases and closings, and the planned balance. Red, then green.
4. **The plan and `plan`** (R16 to R20): the order, the references, the text and the verb. The figure of R19 is written into its test in the green commit, and LG1 R19 names the verb in the same commit. Red, then green.
5. **Booking a business date** (R21, R22, R24 to R26, R31), on a Fineract that holds none of it. The stand-in that holds a bank and the canned responses come in here, and LG1 R19 names `book` in the green commit. Red, then green.
6. **What `book` refuses before it books** (R22, R23). Red, then green.
7. **A run that stops, and a second run** (R28 to R30). Red, then green.
8. **A different Fineract** (R27). Red, then green.
9. **The live checks** (R33). Tests and no production code: written, shown to be skipped without the variable, and passed once against a Fineract that `book` has booked.
10. **Wiring: how to work** (R32, R34). `legacy/README.md`, LG1 R33, and the ten steps shown by hand, with the times seen in steps 3 and 7.

`Tooling` still declares no package: the base class library has SHA-256.

LG3 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../roadmaps/lg-legacy-bank.md](../roadmaps/lg-legacy-bank.md) | Section 7, rows 3, 12 and 13, which this spec proposes. Items LG4 and LG6, which take up what `book` asks of the business date and what LG3 saw of Fineract. The tracking table, and section 9. |
| With this spec | [../glossary.md](../glossary.md) | The terms "customer number" and "generator reference". |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| Step 4 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | R19: the verb `plan`. |
| Step 5 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | R19: the verb `book`. |
| Step 10 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | R33: `legacy/README.md` describes eight verbs. |
| When LG3 lands | [../README.md](../README.md), [../roadmaps/lg-legacy-bank.md](../roadmaps/lg-legacy-bank.md) | "Current work", and the tracking table. |
