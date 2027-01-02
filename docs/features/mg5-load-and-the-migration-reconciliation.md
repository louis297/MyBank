---
title: "MG5: Load, and the migration reconciliation"
status: accepted
language: en
created: 2027-01-01
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/operator-routes.md
  - docs/roadmaps/mg-migration.md
  - docs/roadmaps/pe-products-and-eod.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0010-what-a-migration-brings-into-the-new-core.md
  - docs/features/sk1-solution-and-reference-checks.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/pe1-products.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/lg5-control-reports.md
  - docs/features/mg4-the-extract.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg9-transform-and-package.md
  - docs/guides/migration-tool.md
  - docs/guides/build-and-test.md
  - docs/features/mg7-the-mock-run-by-one-command.md
---

# MG5: Load, and the migration reconciliation

The seventh item of the [MG roadmap](../roadmaps/mg-migration.md), and the first that brings a legacy bank into the new core. It stands on [MG9](mg9-transform-and-package.md) R9 to R17 and R22 for the files of a package and for the control totals; on [MG3](mg3-the-load-path-in-the-new-core.md) R5 to R9, R13, R19 and R24 to R26 for what the new core takes on; on [MG2](mg2-data-profiling-and-the-mapping-spec.md) R31, R32, R34 and R38 for the reference data of a core that is loaded and for what each cleansing rule changes of a figure; on [ADR 0010](../adr/0010-what-a-migration-brings-into-the-new-core.md) points 7, 8, 13 to 16, 23, 30 and 42 to 45, which its point 47 gives to MG5; on [ADR 0002](../adr/0002-database-and-schema-management.md) points 10, 13, 21 and 43 for the login, the tables that are written once, the start-up check and work in pages; on [ADR 0001](../adr/0001-modules-and-hosts.md) points 5, 20, 27 and 36 for what the migration tool may reference and how it reaches the core; on [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R9, R10 and R13 for tax data; and on [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R4 and R7 and [PE2](pe2-accrual-and-interest-payment.md) R30 for the trial balance and the two comparisons of the core.

This spec was written on 2027-01-01, when MG9 had landed, was accepted on that day, and has landed.

## Summary

Until now a package is written and nothing reads it, and the new core can take a bank on only when a test asks it to. MG5 builds the two verbs that stand on the bank's side of a package. `load` reads a package and has the new core take it on, page by page. `reconcile` sets the loaded core against the control totals of the package, layer by layer, and writes the reconciliation report. With them a migration is whole from Fineract to a proof, but for the one command that runs every part (MG7).

It adds:

- the verb `load <package>` of the migration tool, in `Migration`. It holds a package to its control file and to the core's own types before it writes anything, looks at the core's business date and reference data, begins the batch, has the core take on the customers, their tax data, the accounts and the balances of the GL accounts, ends the batch, and says what each migration transit account then holds;
- the verb `reconcile <package> <file>`, which reads the package and the core, writes nothing into the database, and writes the reconciliation report: five layers, and what the core's own comparisons say;
- the reader of a package, which is `Migration`'s own code and shares none with the writer on the legacy side;
- one schema script, `Core.Ledger`'s, with the record of a batch: that it was begun, with which package, and that it ended. Two use cases of the ledger write it, and one read gives it;
- three reads of what a batch took on, two in `Core.Accounts` and one in `Core.Interest`;
- form `2` of the cleansing report and of a package, on the legacy side: three kinds of line say a little more, so that two control totals can be explained to the unit;
- one more operator route that refuses a request id of a taking on;
- what a load and a reconciliation of each of the two baselines hold, worked out by hand on 2027-01-01, for the build to be held to; and the measurement that row 31 of the roadmap asks for.

It adds no host, no route, no health check, no metric and no step of EOD, and nothing under `docs/contracts/`. It changes nothing under `legacy/`. When MG5 has landed, the repository has one new file under `database/schema/`:

```
database/schema/
  0033_batches.sql
```

It makes the choices the roadmap and the specs before it left to it.

| Left by | Choice | Rule |
|---|---|---|
| Row 23, the rest; ADR 0010 points 42 to 44 | **The record of a batch** is two tables of the module schema `core`, owned by `Core.Ledger`, each written once: that a batch was begun, with the SHA-256 of the control file of its package and the day as at; and that it ended. Beginning a batch is the first thing that a load writes, in a transaction of its own. The migration tool has no schema and owns no table (ADR 0001 point 33). | R9 to R12 |
| Row 23 | A batch number that has ended is refused. One that was begun with the same package and has not ended goes on. One that was begun with another package is refused. The load asks every page again, and the core answers what is there from its keys (MG3 R25). The load keeps no place of its own. | R10, R19 |
| MG3 R5 | **The takings on do not read the record.** The core still decides nothing by a batch number but what a repeat is told. The other way is a foreign key from each take-on record to the record of the batch. The core would then refuse a taking on of a batch that was not begun, and every test and the fixture of MG3 R33 would begin a batch first. Nothing but the load takes anything on outside the tests, so it is not built. | R12 |
| Item MG5; row 15 | **What a load needs to find.** A core whose business date is the day after `D`, open and taking business; the products that the package names; the GL accounts that it brings a balance for; and a migration transit account for each currency. The load sets no first business date and makes no reference data. Every lack is listed before anything is written. It does not ask that the core is empty. | R14 |
| MG2 R34; MG9 R14 | **The load holds a product to its rate.** A product that the package names with a rate has to pay exactly that rate on the business date of the load, with one tier. A rate can be changed from a later date, and not for a date that has come (PE1 R12): the first accrual of every account is of the business date of the load. | R14 |
| MG3, "It leaves these to later items" | **The migration transit accounts are settings** of the two verbs, one for each currency, as the settlement accounts are settings of the new-core adapter (MG1 R5). A package names none: reference data is not migrated. | R3 |
| MG3, the same | The load asks under the name `migration-load`. | R15 |
| MG3 R7; ADR 0010 point 23 | **The load says what each migration transit account holds, and its exit status says whether that is zero.** It exits with `3` when the package was taken on whole and one of them does not hold zero. It makes no posting to bring one there. The reconciliation then says by how much, and at which layer. | R20 |
| MG9, "What these rules do not see" | **What a load holds a package to** beyond its control file: the form of every line, the core's own types for every value, and the records to each other. It sets nothing of the data files against a control total: that is the reconciliation's. | R5 to R8 |
| Row 25 | **Five layers**: `counts`, `totals`, `records`, `trial-balance` and `accrued-interest`, each with its two sides named. A later layer is reported when an earlier one fails. The third is the layer that the roadmap calls the balance per account, and it sets everything that a record of the package says against the core, customers too. | R26 to R32 |
| Row 25 | The report also says what the core's own comparisons say: the comparison of the subledger with the GL, and the comparison of interest. `reconcile` asks for no proof run, which would be a record. | R33 |
| Row 25 | **The reconciliation report** is text in a fixed form, like the control report. It holds no time, so the same package and the same core give the same bytes. It holds no name and no tax number. | R34 |
| Item MG5 | **Two verbs, and not one.** A load ends when the package is in the core, whatever a reconciliation will say of it. The mock run asks for one after the other (MG7). | R2 |
| Row 31 | What a load and the first closes cost is measured once, by a test that runs only when it is asked for, with 100,000 accounts. | R39 |

Five of these go further than the roadmap asked. The user accepted them with this spec, on 2027-01-01.

1. **The cleansing report and the package get form `2`** (R35). This changes code of MG9, which has landed, and the two baseline packages are made anew. The reason is under "What was found while this spec was written".
2. **`reconcile` is refused unless the batch has ended and the business date of the load is still the core's business date** (R25). After a close the books are no longer as at `D`.
3. **The exit status `3` of `load`** (R20), by the pattern of the legacy tooling's `report` (MG6 R36).
4. **The load holds a product's rate** (R14), which MG2 R34 left open.
5. **The route that sets tax data refuses a request id that begins with `TKO-`** (R16), as four routes do since MG3 R20.

MG5 leaves these to later items:

- the one command that runs a migration, what it resets, how it sets the first business date and makes the reference data, and where it puts the package and the report. [MG7](mg7-the-mock-run-by-one-command.md) has built it: the script `mock-run.sh`, which asks for `load` and then for `reconcile` (MG7 R10 to R13; row 26);
- step 8 of the closing demo, and what a hand changes so that a load goes on to a reconciliation that fails (MG7 R17; MG9, "MG9 leaves these to later items"). R5 and R8 say what a load takes: a package whose data file was changed with its line of the control file;
- a legacy-bank check that goes from Fineract to a reconciliation (MG7 R19);
- the parallel run, which [MG8](mg8-the-parallel-run.md) has built, and whether a close compares interest and tax (row 30). A close compares neither: `forward` asks the core for both after each close of a parallel run (MG8 R21);
- holding a close back while a batch is loaded in part, and the freeze window (CO3; ADR 0010, "What is left open");
- copying a package to another machine (CO5). The check of R5 is the check on arrival;
- a second batch, a load into a core that has business of its own, and a customer whom two batches bring (CX4). "What these rules do not see" says where MG5 stops;
- an operator route that reads a batch. Nothing needs one yet.

### What was found while this spec was written

No code was changed for this spec. The figures of R38 were worked out on 2027-01-01 from the two packages that MG9 made of the baselines, which are kept outside the repository. Nothing was written, and no bank was read. The script under "Tables" was not run: it is written by the pattern of `0022_eod_steps.sql` and of `0031_taken_on.sql`, and the red commit of its step runs it first.

- **Two control totals cannot be explained from a cleansing report of form `1`.** The control totals count the accounts in use by the product code of the legacy product. `CR5` takes 301 accounts of the migration bank on under `SNZD-OLD`, and its line names that code and not the code that the control total counts the account under. So the difference between 349 and 48 can be stated only by knowing the mapping, which nothing after a package knows. And the control totals count the accounts of each currency in any state, where the lines of `CR1` and `CR4` name an account without its currency. MG9's table of control totals says what each is set against, and for these two the package does not say enough. R35 puts both right.
- **A core with reference data always has a business date.** A GL account and a product are opened on a business date (CL3 R8; PE1 R7). So the roadmap's "a new core with its reference data and no account, or one that already has a business date" is one case and not two: an operator sets the first business date before the chart, and the load finds it (R14).
- **The opening accrued interest holds no batch number** (MG3, "Tables"). So `Core.Interest` cannot give what a batch brought by itself, and gives it for a list of accounts that `Core.Accounts` named (R24).
- **`Core.Accounts` has no read of many accounts by their numbers.** So a load does not look, before it writes, for a number of the package that the core already has. The core answers that when the page is asked for (R18).
- **The route that sets tax data takes a request id that begins with `TKO-`.** MG3 R20 closed four routes to such ids, and tax data is set by a fifth (R16).
- **`Platform` and the core projects reference the ASP.NET Core framework**, for the operator frame and the routes that a host maps. `Migration` gets it with them. MG4 R1 said that the command does not use it, and that changes in words: it serves nothing (R1).
- **The migration transit account has large debits and credits and a balance of zero** after a load. So the layer of the trial balance compares the balance of each GL account, by its side, and not the sums of its lines (R31).
- **Every opening accrued interest of both baselines has two decimal places.** So in both banks the rounded figure is the figure, and the interest payable holds exactly the sum that the control report gives less `CR2`.
- **In both baselines one page carries every customer, and one every account.** The migration bank has 361 customers and 425 accounts with 30 holds. So the tests, and not the baselines, show more than one page (R36).

## Rules

The words of MG9, MG3 and MG2 hold here: the migration tool, the legacy side, an extract, a package, the control file, the cleansing report, a control total, an amount in a package, `D`, a batch number, the day as at, a page, taken on, already taken on, brought, left out, the first opening day, the day that an account brings, a migration transit account, an opening posting, the opening accrued interest, a take-on record. The words of CL1, CL3, CL6, PE1, PE2 and PE4 hold for the core: the business date, taking business, "try again later", a picture, a module transaction, who asks, the trial balance, the comparison of the subledger with the GL, the comparison of interest, a rate set, tax data. Words added below.

- **To load** a package is to have the new core take on what it holds. **A load** is one run of the verb `load`.
- **The name of a package** is the SHA-256 of the bytes of its control file, as 64 hexadecimal digits in lower case (MG9 R17).
- **The business date of the load** is the day after `D` (ADR 0010 point 13; MG2, "Rules").
- **The record of a batch** is its row of `core.BatchBegun` and, when it has one, its row of `core.BatchEnded` (R9). A batch is **begun** when it has the first, and has **ended** when it has both.
- **A package as read** is what the reader of R5 to R7 gives: every record of the four data files in the core's own types, the cleansing report line by line, and the control file.
- A load **stops** when the core gives it an answer of R18. What it wrote stays.
- **A layer** is one part of the migration reconciliation, with two **sides** (R26). **A figure** is one count or one sum of a layer (R27). What stands between the two sides of a figure is **stated**: by a cleansing rule, or by the opening accrued interest. A figure **agrees** or **differs**. A layer **passes** or **fails**.
- **The reconciliation report** is the file that the verb `reconcile` writes (R34).

### The command, the projects and the settings

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **`Migration` composes the core.** The project gets references to `Primitives`, `Platform`, `Core.Ledger`, `Core.Products`, `Core.Accounts`, `Core.Interest` and `SchemaApplicator`, beside `Migration.Extract`. The table of ADR 0001 point 5 allows each. It references no other project: not `Core.Eod`, because a load closes no date; not `Channels`, `Payments` or a backend; and not `ServiceDefaults`, because it is no host. It composes the three modules of the core as a host does, by their compositions, with the tax rule and the account number rule that the hosts compose (PE4 R26; CL2 R9). It has no health check, no telemetry, no route and no scheduled work. The ASP.NET Core framework comes with the core projects, and the command serves nothing with it. The reader of a package, the load and the reconciliation are code of `Migration`, and name nothing of Fineract's: the check of CH9 R6 looks into the project as before (MG4 R3). `Migration.Extract` changes in R35 alone, references no project, and offers no new verb. This changes MG4 R1. | ADR 0001 points 5, 7, 9, 10, 27 and 36; MG roadmap, section 7, row 5; MG4 R1 to R3 | Architecture test; tests |
| R2 | **Two verbs.** `dotnet run --project src/Migration -- load <package>` and `dotnet run --project src/Migration -- reconcile <package> <file>`. They are verbs of `Migration`'s own, beside those that the legacy side offers, and the usage names them all. [MG8](mg8-the-parallel-run.md) R16 and R23 added `forward` and `compare`. `<package>` is the folder of a package. `<file>` is where the reconciliation report is written (R34). Each verb exits with `0` when it was carried out and found nothing wrong; with `1` when it was refused, stopped or failed; and with `2` when the arguments or the settings are wrong, in which case it read no file and connected to nothing. `load` exits with `3` when the package was taken on whole and a migration transit account does not hold zero (R20). `reconcile` exits with `3` when the report was written and the reconciliation fails (R25). Neither verb reads a configuration file, asks anything of Fineract, or reads an extract or a control report. This adds to MG4 R5. | MG roadmap, item MG5 and closing demo, steps 4 and 7; MG4 R5; MG6 R36, as the pattern | Tests |
| R3 | **The settings** are environment variables, with the names and the forms that a host has for the same things ([../guides/host-configuration.md](../guides/host-configuration.md)). `ConnectionStrings__Core`: the connection string of the module login of `core`. `Bank__TimeZone`: the bank's time zone, with no default. `Core__Eod__StartTime`, which may be left out: the EOD start time, so that the command and the hosts agree on when a date is due. `Migration__TransitAccounts__<currency>`: the GL account number of the migration transit account of a currency, for example `Migration__TransitAccounts__NZD` with `1090-NZD`. The currency is its code in capital letters, and one at least is needed. Both verbs read the same settings, and a reconciliation is given the migration transit accounts that its load was given. [MG8](mg8-the-parallel-run.md) added a verb that reads other GL accounts: `forward` reads `Migration__SettlementAccounts__<currency>` in the place of the migration transit accounts, in the same form (MG8 R16). `compare` reads neither (MG8 R23). A variable of a kind that a verb does not read is no setting of that verb, and it does not look at it. A setting that is missing or not in its form is a wrong setting: the verb exits with `2`, and names the variable and never its value. So is a connection string of the owner login or of an administrator in `ConnectionStrings__Owner` or `ConnectionStrings__Admin`: the migration tool holds neither (ADR 0002 point 10). The command does not ask whether a GL account that a setting names exists: R14 does. | ADR 0002 point 10; ADR 0003 points 26 and 33; CL1 R28; MG1 R5, as the pattern; MG3 R7 | Tests |
| R4 | **The start-up check, and the login.** Before a verb of MG5 reads a package, it makes the start-up check, as the module login of `core`: the schema journal names exactly the scripts that the build carries, with the same hashes (ADR 0002 point 21). The check of a host asks for the connection strings of all three modules, so `SchemaApplicator` offers a second form of it, for `core` alone (SK3 R1). When it does not, the verb exits with `1` and has read nothing else. This is the first verb of the migration tool that connects to a database, and the check that MG4 R1 left to it. The command connects as the module login of `core` and as no other: it composes no other module. It changes no schema, and it writes to no table but through the use cases of R10, R11, R15, R16 and R17. `reconcile` writes to none. The three verbs of the legacy side still connect to nothing and make no check. | ADR 0002 points 10 and 21; ADR 0010 point 8; MG4 R1; SK3 R1 | Tests |

### A package as it is read

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **The reader, and the files held to the control file.** `Migration` has one reader of a package, and both verbs use it. It is written from the tables of MG9 R9 to R17, as the writer on the legacy side is, and the two share no code: after cutover the legacy side can be deleted, and the load stays. The reader takes a folder that holds the six files of MG9 R9 and no other entry. It reads `control.json` first: one line, one JSON object with the members of MG9's table "The control file" in its order, and the `form` `2` (R35). It then takes the size and the SHA-256 of each of the five other files as they lie on the disk, and holds each to its line of `files`. A folder with a file more or a file less, a control file of another form, and a file whose size or SHA-256 is not the control file's are each refused: the verb exits with `1`, names the file, and has read no record and written nothing. So a package in which one byte of a data file was changed is refused before the load writes anything. The reader writes nothing into the folder. | MG roadmap, closing demo, step 7, and section 7, row 23; MG9 R9 and R17; ADR 0010 point 7 | Tests |
| R6 | **Each line to its table.** The reader then reads the four data files and the cleansing report whole, and holds each line to its form. A data file: UTF-8 with no byte order mark; each line ends with a line feed and is one JSON object with the members of its table in MG9, in the order of the table, each there, and no other; a date as `yyyy-MM-dd`; an amount as a JSON string in the form of an amount in a package; the lines in the ordinal order of their text, and no key twice (MG9 R10 to R14). The cleansing report: form `2`, the lines of MG9's table "The lines of a cleansing report" in their order, each `named` line with what its rule names beside the key (R35), the number of each `rule` line the number of its `named` lines, and each `sum` line the sum of what its `named` lines hold in that currency (MG9 R15 and R16). The control totals: the members of MG9's table "The control totals", each in its form, with a count as a JSON number and an amount as the text that the control report had. A line that fails is a refusal, with `1`: the message names the file, the number of the line and the member, and never holds a name of a customer, a tax number or the text of the line. | MG9 R10 to R17 and R22; MG2 R8 | Tests |
| R7 | **In the core's words, and the records held to each other.** Every value of a record is made into the type that the core's public interface takes, by the table "What a package is held to" below, and a text that makes none is a refusal of R6's kind. So nothing reaches a use case that the core's own types would not let a caller say (MG3 R14). The reader also holds the records to each other: every account names a customer of `customers.jsonl`; every account names a product code of `products.jsonl`, in the currency of that record; `products.jsonl` has no product code that no account names; the holds of an account add up to no more than its balance, and are 5,000 at most; no GL account number is in `gl-balances.jsonl` twice. It holds the dates to `asAt`: the first opening day and the day that an account brings are not after it. It reads each tax number by the tax rule that the core is composed with, and asks the rule whether a customer of that kind may have that tax data from the business date of the load (PE4 R8 to R10). Each of these is something that the core would refuse page by page (MG3 R13 and R24): the reader finds it before the first page is asked for. | MG3 R11, R13, R14 and R24; PE4 R8 to R10; MG9 R12 to R14; MG roadmap, section 7, row 16 | Tests |
| R8 | **What the reader does not ask.** It sets no figure of the data files against a control total, and no line of the cleansing report against a record: a package says nothing of whether it will pass (MG9 R24), and the reconciliation says it of a loaded core. It needs neither the extract nor the control report that the package names. It does not ask who made the package. A package that a hand changed together with its control file is read as it is. It knows nothing of the mapping: not which product a legacy product became, and not which GL account. Of the cleansing rules it knows their ids and the form of their lines, and the reconciliation knows what each changes of a figure (R27). | MG9 R24 and R25; MG roadmap, principles 1, 3 and 4, and closing demo, step 8 | Tests; review |

What a package is held to (R7). "Type" names the type of the core's public interface, or of `Primitives`, that the value is made into.

| Value | Type | Held to |
|---|---|---|
| `batchNumber` | A batch number (MG3 R5). | 1 to 999,999. |
| `asAt`, `firstOpenedOn`, `unusedSince` | A day. | The two days of an account are not after `asAt`. |
| `customerNumber` | A customer number (CL2 R6). | It is not in the core's range (MG3 R11). |
| `kind`, `name` | A customer kind and a customer name (CL2 R5). | `person` or `organisation`. 1 to 140 characters, none of them a control character. |
| `taxData.taxNumber` | A tax number, as the tax rule reads it (PE4 R8 and R9). | The rule reads the text. |
| `taxData.chosenRate`, `taxData.exempt` | A tax rate or none, and a yes or no. | With the tax number, tax data that the customer's kind may have from the business date of the load (PE4 R10). |
| `accountNumber` | An account number, as the account number rule of the core reads it (CL2 R9). | The rule reads it, and it is not one of the rule's own serials (MG3 R11). |
| `productCode` | A product code (PE1 R6). | |
| `currency` | A currency of `Primitives`. | Of an account: the currency of its product in `products.jsonl`. |
| `balance` of an account | `Money`, in the currency of the account. | At or above zero, in whole minor units. |
| `openingAccruedInterest` | An unrounded amount (PE2 R2). | At or above zero, with eight decimal places at most. |
| `holds[].amount`, `holds[].statedReason` | `Money` and a stated reason (CL5 R10). | Above zero, in whole minor units. |
| `freeze.blocks`, `freeze.statedReason` | What an account freeze blocks, and a stated reason (CL5 R13). | `debits` or `allActivity`. |
| `glAccountNumber`, `type` | A GL account number and a GL account type (CL3 R8). | One of the five types. |
| `balance` of a GL account | `Money`, in the currency of the record. | Other than zero, in whole minor units. |
| `rate` | An annual rate (PE1 R9), or none. | |

### The record of a batch

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **The script, and what the database keeps.** `0033_batches.sql` is `Core.Ledger`'s. It creates `core.BatchBegun` and `core.BatchEnded`, as "Tables" has them. Each row is written once: the module login can neither update nor delete one (ADR 0002 point 13). The database keeps: one row for a batch number, from 1 to 999,999; a name of a package that is 64 hexadecimal digits in lower case; that a batch ended only when it was begun, once, and on the business date on which it was begun, which is the day after its day as at. It does not keep that anything was taken on under a batch number, or that a batch which ended is whole. The record lies in the database that the batch is loaded into, so it is backed up, restored and reset with what was loaded (ADR 0010 point 43). `Core.Ledger` maps the two tables in its `DbContext`, and the check of its model against the database passes. This is what ADR 0002 left to the MG roadmap. | ADR 0010 points 42 and 43; ADR 0002 points 13, 16, 17, 36 and 37; MG roadmap, section 7, row 23 | The database; script tests |
| R10 | **Beginning a batch.** `Core.Ledger` has a use case that is given a batch number, the name of a package, the day as at, and the name of who asks. It is one module transaction, run in the way of CL3 R1. It goes through these steps, and answers at the first that gives an answer. (1) It takes the business date. (2) It reads the record of the batch. When the batch was begun with another package or another day as at: **refused**, `otherPackage`. When it has ended: **refused**, `batchLoaded`, with the business date on which it ended. Both are so whatever the state of the business date. (3) When the core is not taking business, the answer is "try again later". (4) When the day as at is not the day before the business date: **refused**, `notTheDayBefore`, with the business date (MG3 R6). A batch that was begun and has not ended is told the same once its business date is closed: it cannot go on. (5) When the batch was begun: **already begun**, and nothing is written. (6) It writes the row, with the business date as the date on which the batch was begun, who asked and the system time, and answers **begun**. Of two requests at once for one batch number, one writes; the other is refused by the key, is run once more, and is answered at step 2 or step 5. The record is the first thing that a batch writes, and no page is asked for before it is there (R13). | ADR 0010 points 13, 42 to 44; ADR 0003 points 22 and 23; MG3 R6; CL3 R1 and R15, as the pattern | The database; tests |
| R11 | **Ending a batch.** `Core.Ledger` has a use case that is given a batch number, the name of a package, and the name of who asks. (1) It takes the business date. (2) It reads the record. No row: **refused**, `notBegun`. Another package: **refused**, `otherPackage`. Ended: **already ended**, whatever the state of the business date. (3) "Try again later". (4) `notTheDayBefore`, by the day as at of the record. (5) It writes the row, with the business date, who asked and the system time, and answers **ended**. The core does not know whether a batch is whole (MG3 R5). The load says that it is, by asking for this when the core has answered every record of the package as taken on or as there already (R13). Of two requests at once, one writes, and the other is answered **already ended**. Nothing is refused for a batch that has ended but a load of it: the core takes on what it is asked to, as before. | ADR 0010 points 16, 42 and 44; MG3 R5 | The database; tests |
| R12 | **The read of a batch, and what the core does not do by it.** `Core.Ledger` has a read that is given a batch number and gives the record: the name of the package, the day as at, the business date on which the batch was begun, who asked and when, and the same three of its end, or that it has not ended; or that there is no such batch. It takes no lock and changes nothing. The three takings on of MG3 do not read the record, and no foreign key ties a take-on record to it: MG3 R5 stands, and the core decides nothing by a batch number but what a repeat is told. No close is held back for a batch that has not ended (ADR 0010 point 16). Both use cases are logged, one entry of level `Information` each, with the batch number, the first twelve digits of the name of the package, and who asked. A refusal with `otherPackage` or `batchLoaded` is logged at level `Warning`. No operator route reaches the use cases or the read. The composition of `Core.Ledger` adds the three, so both hosts have them and call none. | MG3 R5 and R32; ADR 0010 point 16 and "What is left open"; CL3 R23 | Tests; review |

### The load

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R13 | **What the verb `load` does, in this order.** (1) It reads the settings (R3) and makes the start-up check (R4). (2) It reads the package, and holds it to R5 to R7. (3) It reads the record of the batch (R12). When that says that the batch has ended, or was begun with another package, no load can go on with it, and step 4 refuses it, whatever else the core lacks. Otherwise the load looks at the core, and lists what R14 asks for and the core lacks. (4) It begins the batch (R10). (5) It has the core take on the customers, page by page (R15), and after each page sets the tax data of the customers of that page (R16). (6) It has the core take on the accounts, page by page (R15). (7) It makes the opening posting of each GL account of `gl-balances.jsonl` (R17). (8) It ends the batch (R11). (9) It reads what each migration transit account holds, and says it (R20). Nothing is written to the database before step 4, so a refusal of the steps before it leaves the core as it was. Each of the steps 4 to 8 is one use case of the core, or one for each page or record, each in a transaction of its own (ADR 0002 point 43). The load sets no first business date, opens no GL account and no product, closes no date, and writes nothing to the channel store or to the payments module's store (ADR 0010 point 5). | MG roadmap, item MG5 and principles 2 and 4; ADR 0010 points 7, 8, 10, 14 and 16; ADR 0002 point 43 | Tests |
| R14 | **What a load needs to find.** The load reads the business date, the chart and the products of the core, and is refused, with `1`, unless all of the table "What a load needs to find" below holds. It gathers every lack before it says any: the message has one line for each, with the product code, the GL account number or the currency. A core that has no business date, and one whose business date is another day than the day after `asAt`, are refused with both dates named: an operator sets the first business date, by the step of CL1 R10, before the reference data is made, and a mock run does it (MG7; ADR 0010 point 14). The load does not ask that the core holds no customer and no account: a number of the package that the core already has is found when its page is asked for (R18). This is what MG2 R31 and R34 gave the load to refuse. | MG2 R31, R32 and R34; MG9 R14; ADR 0010 points 13 to 15; ADR 0003 points 24 and 33; MG roadmap, section 7, rows 15 and 16; PE1 R6 and R12 | Tests |
| R15 | **Pages.** The customers are taken on in the order of `customers.jsonl`, 500 to a page, by the use case of MG3 R13. The accounts are taken on in the order of `accounts.jsonl`, by the use case of MG3 R24: a page is the longest run of lines that has 500 accounts at most and 5,000 holds at most. The load gives each page the batch number of the control file, `asAt` as the day as at, the migration transit account of each currency of the page, from the settings, and the name `migration-load` as who asks. The same package gives the same pages, in the same order, in every run. A page is asked for when the page before it was answered, and never two at once in one load. The customers come before the accounts, because an account is refused without its customer (MG3 R19). | MG3 R13, R19 and R24; ADR 0002 point 43; ADR 0010 point 10 | Tests |
| R16 | **Tax data.** For each customer of a page whose record has tax data, the load asks the use case of PE4 R13 once: the customer number, the business date of the load as the date from which the tax data holds, the tax number, the chosen rate or none, whether the customer is exempt, the name `migration-load`, and a request id of a taking on. That id is `TKO-T-` and the customer number, as `TKO-T-C000123`, made by one piece of domain code of `Core.Interest`. An answer of **set** or **already set** is what the load expects. A customer whose record has no tax data is asked nothing for: the core then holds nothing of that customer, and the tax rule says what that means (MG2 R23). The tax data is set before any account is taken on, and so before any close can pay interest. No operator's request takes such an id: `POST /operator/core/customers/{customerNumber}/tax-data` answers `400` for a `requestId` that begins with `TKO-`, as the four routes of MG3 R20 do. This is what MG3 left for tax data, and it adds to PE4 R13 and R25. | MG2 R23 and R34; MG3 R20 and "What these rules do not see"; PE4 R13; ADR 0010 point 34 | Tests |
| R17 | **The balances of GL accounts.** For each record of `gl-balances.jsonl`, in the order of the file, the load asks the use case of MG3 R9: the batch number, the day as at, the GL account number, the balance as `Money` with its sign, the migration transit account of the currency, and the name `migration-load`. The core books it on the side that the type of the GL account and the sign give. The balance that `CR3` moved to a GL account of its own is one of these records, and the load does not know it from the others (ADR 0010 point 24). The GL accounts come after the accounts, so until the last of them the migration transit account holds what the load has not yet matched. The opening accrued interest needs no call: the use case of the accounts posts it (MG3 R23). | MG3 R9 and R23; MG9 R14; ADR 0010 points 18, 22 and 24 | Tests |
| R18 | **An answer that stops a load.** The table "What the core answers a load" below says what each answer means. An answer of the first kind lets the load go on. Any other **stops** it: the load takes in every answer of the page, writes one line to standard error for each record that was refused, with its customer number, its account number or its GL account number and the reason, asks for nothing more, and exits with `1`. It does not try the page again by itself. What was taken on stays: the batch is begun, and has not ended. R14 and R7 make most refusals impossible on the core that the load looked at. Three can still come: a number of the package that the core holds already for something else; a business date that moved on between two pages (MG3 R6); and a core that takes no business for a while. The first has no way on but a reset or a restore (MG3 R10). After the second, the load cannot go on either (ADR 0010, Consequences). After the third, the load is run again. | MG3 R6, R10, R13, R24 and R25; ADR 0010 points 13 and 16; MG roadmap, principle 6 | Tests |
| R19 | **A load that stopped, a batch that comes twice, and two at once.** A load that stopped, or was killed between any two of its transactions, is run again with the same package. R10 answers **already begun**, and the load asks for every page from the first: the core answers what is there as taken on already, set already or posted already, writes nothing of it (MG3 R25), and takes on the rest. So the books are, at the end, those of a load that never stopped, and nothing is there twice. The load keeps no record of how far it came. The same batch number with another package is refused at step 4 of R13, `otherPackage`, and so is the same package once its batch has ended, `batchLoaded`: each exits with `1` and asks for no page. Both are so after the business date of the load was closed too (R10). For `batchLoaded` the load then says what the migration transit accounts hold, and exits with `3` when one is not at zero (R20). Two loads at once of one package write nothing twice (MG3 R26): each page is written by one of them and found by the other, the second to end is answered **already ended**, and both exit with the same status. No lock keeps a second load out. | ADR 0010 points 42 to 45; ADR 0002 point 43; ADR 0001 point 26; MG3 R25 and R26; MG roadmap, closing demo, step 7 | Tests |
| R20 | **The migration transit accounts at the end.** When the batch has ended, the load reads the balance of the migration transit account of each currency that the package brought anything in, by the read of CL3 R22, as the books stand, and writes one line for each to standard output. When each holds zero, the load exits with `0`: the whole trial balance of the package came (ADR 0010 point 23). When one does not, it exits with `3`. The package was then taken on whole, and it does not balance: something is missing from it, or is in it twice. **A load of a batch that has ended says it again**, and was given that on 2027-01-02. The load that ended the batch may have been killed before it came to this step, and no later one gets past `batchLoaded`. So that refusal writes the same lines, as the books stand, and exits with `3` when one of the accounts is not at zero, and with `1` when each is. It looked at no settings (R13), and leaves out a currency whose migration transit account they do not name, or name wrongly. The load makes no posting to bring a balance to zero, and takes nothing back. The reconciliation says by how much each side differs, and at which layer (R31). A package that the verb `package` wrote brings each to zero, because the transform stops otherwise (MG2 R38). This is what MG3 R7 left for the load to read and to say. | ADR 0010 points 23 and 24; MG3 R7; MG2 R38; MG roadmap, principle 2 and closing demo, step 8 | Tests |
| R21 | **What the verb says.** On standard output, one line each, in this order: `package` with the name of the package; `batch` with the batch number; `as-at` with `D`; `business-date` with the business date of the load; `batch begun` or `batch going-on`; `customers`, `tax-data`, `accounts` and `gl-balances`, each with two numbers, how many the core took on, set or posted in this run and how many it found there; `batch ended`; and one line `transit <currency> <GL account number> <balance>` for each migration transit account of R20, in the order of the currencies. A load that stops writes the lines of what it finished, and one that is refused with `batchLoaded` the lines `transit` after the first four. On standard error it writes why it was refused or stopped. The core logs each taking on (MG3 R31): the command writes the entries of level `Warning` and above to standard error, and drops the others. No line of either output holds a name of a customer, a tax number, a stated reason or a balance of an account. | MG4 R5; MG3 R31; MG2 R8; MG roadmap, closing demo, step 4 | Tests |

What a load needs to find (R14). Every row is looked at, and every lack is listed.

| Of | It needs |
|---|---|
| The business date | The core has one. It is open, and the core is taking business. It is the day after `asAt`. |
| Each product of `products.jsonl` | The core has a product with that code, in the currency of the record. |
| Each product whose record has a `rate` | It pays interest and names its GL accounts of interest (PE2 R8), and the rate set that holds on the business date has one tier, from zero, at that rate (PE1 R10). |
| Each product under which an account brings an opening accrued interest above zero | It pays interest and names its GL accounts of interest (MG3 R21). |
| Each GL account of `gl-balances.jsonl` | The chart has it, with the type and the currency of the record, and no accounts stand under it. |
| Each currency in which an account brings a balance above zero, or a GL account brings a balance | A setting names its migration transit account. The chart has that GL account, in that currency, with no accounts under it, and `gl-balances.jsonl` brings no balance for it (MG3 R7). |

What the core answers a load (R18):

| Asked for | The load goes on | The load stops |
|---|---|---|
| Beginning the batch (R10) | **Begun**; **already begun**. | **Refused**, with `otherPackage`, `batchLoaded` or `notTheDayBefore`; "try again later". |
| A page of customers (MG3 R13) | Every customer **taken on** or **already taken on**. | A customer **refused**; "try again later". |
| The tax data of a customer (PE4 R13) | **Set**; **already set**. | **Refused**; **request id reused**; "try again later". |
| A page of accounts (MG3 R24) | Every account **taken on** or **already taken on**. | An account **refused**; `notTheDayBefore`; "try again later". |
| The opening posting of a GL account (MG3 R9) | **Posted**; **already posted**. | **Refused**, by the use case or by the ledger; "try again later". |
| Ending the batch (R11) | **Ended**; **already ended**. | **Refused**; "try again later". |

### What a batch took on, as the core gives it

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R22 | **The customers of a batch.** `Core.Accounts` has a read that is given a module transaction or none, a batch number, a customer number to begin after or none, and a size from 1 to 1,000. It gives the customers whose take-on record names the batch, in the ordinal order of their numbers, that many at most: each with its number, its kind and its name. It reads by the index that MG3 made for it. | MG3 R29 and "Tables"; ADR 0001 point 20; MG roadmap, section 7, row 25 | Tests |
| R23 | **The accounts of a batch.** `Core.Accounts` has a read that is given a module transaction or none, a batch number, an account id to begin after or none, and a size from 1 to 1,000. It gives the accounts whose take-on record names the batch, in the order of their ids, each with: its id and its account number; its customer number; its product code and its currency; its opening date; its take-on record; from its balance row the kept balance, the amount on hold, the state and the date since which it is unused; its holds in place, each with its money and its stated reason, in the order in which they were placed; and its account freeze in place, with what it blocks and its stated reason, or none. | MG3 R15 to R18 and R29; CL5 R5; ADR 0001 point 20 | Tests |
| R24 | **The opening accrued interest of many accounts.** `Core.Interest` has a read that is given a module transaction or none, and 1 to 1,000 account ids. It gives, for each of them that has one, its opening accrued interest: the unrounded amount, the money that it rounds to, half away from zero (PE2 R3), and the day as at. The record holds no batch number, so the caller names the accounts, from the read of R23. | MG3 R21 and R29; PE2 R3; ADR 0001 point 20 | Tests |

The three reads take no lock, change nothing, and are answered whatever the state of the business date. Given a picture, each reads in it, so the reconciliation sees one moment. No operator route gives them. They add to MG3 R29, which left them to MG5.

### The migration reconciliation

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R25 | **The verb `reconcile`.** It reads the settings and makes the start-up check, as `load` does. It looks at where `<file>` is to lie (R34), and is refused there before it reads anything else. It reads the package, held to R5 to R7. It is then refused, with `1`, unless the record of the batch says that the batch was begun with this package and has ended, and the core's business date is the business date of the load, and is open. A batch that has not ended is not whole, and a core that has closed the date of the load no longer holds its books as at `D`: the first close accrues every account (ADR 0010 point 16). While that date is closing, some steps of EOD have written and others not, so that is refused too, with its own word. It reads everything that a layer compares in one picture, works out the five layers and what R33 asks for, and writes the report. It writes nothing into the database. It exits with `0` when the reconciliation **passes**: every layer passes, and both comparisons of R33 agree. It exits with `3` when the report was written and the reconciliation **fails**. This is the status that a mock run reads (MG7). | MG roadmap, item MG5, closing demo, steps 4, 5 and 8, and section 7, row 25; ADR 0010 point 16; CL7 R1 | Tests |
| R26 | **The sides.** Each layer has a first side and a second side, by the table "The layers" below, and the second is always the core. A figure of the core is read through the public interface of the core projects, by a read that an operator route also gives or by one of R12 and R22 to R24, and never from a table (ADR 0001 point 36). The first side of three layers is a control total. It came from the legacy core's own GL and reports, through the control report and the control file, and the migration tool worked none out (MG9 R24). The first side of the layer `records` is the package. That layer proves the load and not the extract, and the report says so in the line that names its sides. The reconciliation reads no extract and no control report: the control file names both, and the report repeats the three SHA-256. | MG roadmap, principle 1 and section 7, row 25; MG9 R22 and R24; ADR 0001 point 36 | Tests; review |
| R27 | **A figure, what is stated, and no tolerance.** A figure has a first side, the changes that are stated, and the core's side. It **agrees** when the first side with the changes is the core's side, exactly: a count to the unit, and an amount as a decimal with every place that it has. There is no tolerance (MG roadmap, principle 7). Otherwise it **differs**, and the report gives the core's side less what was expected. A change is stated by a cleansing rule, from the lines of the cleansing report: the number of its `named` lines, or its `sum` of a currency. The reconciliation has the table of MG2 R38 as code: which rule changes which figure, and in which direction. One change is stated by something else: the opening accrued interest that the load posted, which the legacy bank's cash based books do not hold (ADR 0010 point 30). A figure may have no change. A layer **passes** when each of its figures agrees and it lists no record. Every layer is worked out and written, whatever the layers before it found. | MG roadmap, principles 6 and 7, closing demo, step 6, and section 7, row 25; MG2 R38; ADR 0010 point 30 | Tests |
| R28 | **The layer `counts`** sets every whole number of the control totals against the core, by the table "The figures of `counts`" below. The core's side counts what the batch took on, by the reads of R22 and R23, and for tax data the customers of the batch that have tax data which holds on the business date, by the read of PE4 R14. Where several rules leave accounts out, an account that two of them name is counted once, under the first of the two. The two SHA-256 of the control totals are held too: the customer numbers that the core gives for the batch, with those that `CR8` names, each followed by a line feed, in ordinal order, have the SHA-256 of `customers.sha256`; and the account numbers, with those that `CR1` to `CR4` name, that of `accounts.sha256` (LG5 R18). So the layer shows not only that as many came as left, but that they are the same ones. | MG9 R22 and R23; MG2 R38; LG5 R18; MG roadmap, closing demo, steps 5 and 6 | Tests |
| R29 | **The layer `totals`** sets the sums of money of the control totals against the core, for each currency: the balances, with what `CR3` left out and what `CR7` changed, against the kept balances of the accounts of the batch; and the amounts on hold, which no rule changes, against the amounts on hold of those accounts. The table "The figures of `totals`" below has them. | MG9 R22; MG2 R38; MG roadmap, section 7, row 25 | Tests |
| R30 | **The layer `records`** sets every record of `customers.jsonl` and of `accounts.jsonl` against the core, and the core's customers and accounts of the batch against the package. It lists each record that differs, with one word for each thing that differs, by the table "The words of `records`" below. A customer: that the batch took it on, its kind, its name, and its tax data as it holds on the business date. An account: that the batch took it on, its customer, its product, its first opening day, the day that it brought, its balance against the kept balance, its holds against the holds in place, one by one in their order, its amount on hold, its account freeze, and that it is `open`. A balance and an amount on hold are written with both figures. A name, a tax number and a stated reason are never written: the word says that they differ. The layer passes when it lists no record. It is the layer that finds two accounts whose balances were exchanged, which the migration transit account does not (ADR 0010, "What is left open"). | MG roadmap, section 7, row 25; ADR 0010, "What is left open"; MG3, "What these rules do not see"; MG2 R8 | Tests |
| R31 | **The layer `trial-balance`** sets the balance of each GL account of the control totals against the core's trial balance as the books stand (CL6 R4), for each currency of the control totals, by the table "The figures of `trial-balance`" below. The balance of a GL account is taken on one side: the side that the control total names, or, for a GL account that the control totals do not name, the side that raises an account of its type. The reconciliation knows which GL accounts are which from the core and from the settings, and from nothing of the mapping: the GL accounts that accounts stand under, from the chart; the interest expense and the interest payable, from the products; and the migration transit accounts, from the settings of R3. Three things are stated. The opening accrued interest stands on the interest expense and on the interest payable of each currency, and nowhere else (ADR 0010 point 30). What `CR3` left out stands on a GL account that the control totals do not name, and is missing from the customer deposits: the two are held together against the legacy bank's deposits (MG2 R38). And each migration transit account holds zero (ADR 0010 point 23). The sums of the two sides of the trial balance are held last. | ADR 0010 points 22, 23, 29 and 30; MG2 R30 and R38; MG9 R22; CL6 R4; MG roadmap, closing demo, steps 5 and 8 | Tests |
| R32 | **The layer `accrued-interest`** has two parts. Every account of the package against the core: the `openingAccruedInterest` of its record is the amount of its opening accrued interest in the core, by the read of R24, or is zero beside an account that has no such record. An account that differs is listed, with both figures. And the sum against the control total, for each currency: the control total `interestNotPosted`, less the `sum` of `CR2`, is the sum of the unrounded amounts that the core holds for the accounts of the batch. Both sides of this layer are the legacy core's own figure, read by two programs: it proves that the figure came whole, and not that the legacy core worked it out rightly (ADR 0010, "What is left open"). | ADR 0010 points 27, 30 and 31; MG9 R22; MG2 R28 and R38; MG3 R21 | Tests |
| R33 | **The core's own comparisons.** After the five layers the report says what the comparison of the subledger with the GL says (CL6 R7), and what the comparison of interest says (PE2 R30; MG3 R29), which since this spec can also be asked for in a picture of its caller, each in the same picture: `agrees`, or `differs` with the number of accounts that differ. A reconciliation passes only when both agree. They are no layer: neither has a side outside the core. They show that the core which was compared is one whose own books hold, so that a figure of a layer is a figure of the ledger and of every balance row alike (MG roadmap, principle 9). `reconcile` asks for no proof run: that is a record, an operator asks for one, and the first close makes one (CL6 R10; PE3 R19). | MG roadmap, principle 9 and closing demo, step 5; ADR 0010 point 46; CL6 R7 and R10; PE2 R30 | Tests |
| R34 | **The reconciliation report** is text in UTF-8 with no byte order mark. Each line ends with a line feed, and its fields are separated by one space. The kinds of line are those of the table "The lines of a reconciliation report" below, in its order. A count is written in digits. An amount, and a change, is written as an amount in a package, with `-` before one below zero (MG9, "Rules"). The report holds no time, no path and no name of a machine or of a user: the same package and the same core give the same bytes, and so two mock runs of one legacy bank give the same report (MG roadmap, closing demo, step 11). It holds no name of a customer, no tax number and no stated reason. It holds customer numbers, account numbers and balances, so it is kept as a package is kept. `<file>` must not exist, the folder that it is to lie in must, and it must lie neither in a working tree of git nor in the folder of an extract or of a package, by the rules of MG4 R27 and MG9 R3. The verb writes the file when every layer is worked out, and writes nothing before. On standard output it writes `package`, `batch` and `as-at` as `load` does; one line for each layer, `layer <name> <passes or fails>`; one line `core <passes or fails>`; and last `reconciliation <passes or fails>`. The form of the report has the number `1`. | MG roadmap, section 7, row 25, and closing demo, steps 5 and 11; LG5 R18, as the pattern; MG4 R27; MG9 R3 | Tests |

The layers (R26), in the order of the report:

| Layer | First side | Second side | What it shows |
|---|---|---|---|
| `counts` | The control totals, with the cleansing report between. | The core. | As many customers and accounts came as the legacy bank holds, less those that a rule names, and they are the same ones. |
| `totals` | The control totals, with the cleansing report between. | The core. | The money of the accounts, and what is on hold. |
| `records` | The package. | The core. | Each record went where the package says. This proves the load, and not the extract. |
| `trial-balance` | The control totals, with the cleansing report and the opening accrued interest between. | The core. | The legacy bank's trial balance came whole, GL account for GL account, and the migration transit accounts hold zero. |
| `accrued-interest` | The package, and the control totals with the cleansing report between. | The core. | Each account's figure, and their sum. |

The figures of `counts` (R28). "Stated" says which rule changes the figure, and how: `-` takes its number off the control total, and `+` adds it.

| Figure | First side | Stated | The core |
|---|---|---|---|
| `customers` | `customers.count` | `CR8` `-`: its `named` lines. | The customers of the batch. |
| `tax-numbers` | `taxNumbersHeld` | `CR8` `-`: its lines with `held`. `CR10` `-`: its lines with `fails` or `text`. | The customers of the batch with tax data that holds on the business date and has a tax number. |
| `accounts` | `accounts.count` | `CR1` to `CR4` `-`: the accounts that each names. | The accounts of the batch. |
| `accounts-by-currency <currency>` | `balances[].accounts` | `CR1` to `CR4` `-`: the accounts of that currency that each names (R35). | The accounts of the batch in that currency. |
| `accounts-in-use <product code> <currency>` | `accountsInUse[].count`, or `0` for a product code that the control totals do not name. One figure for each product code that the control totals, a line of `CR5` or an account of the batch names. | `CR5` `-`: its lines that name the product code as the one that the account came from. `CR5` `+`: its lines that name it as the one that the account is taken on under (R35). | The accounts of the batch under that product. |
| `blocks <what>` | `blocks[].count`, or `0`. Three figures, always: `debits`, `allActivity` and `credits`. | `CR6`: `+` for `allActivity`, and `-` for `credits`. None for `debits`. | The accounts of the batch with an account freeze in place that blocks that. For `credits`, none: the core has no such freeze. |
| `accounts-on-hold <currency>` | `onHold[].accounts` | None. | The accounts of the batch with an amount on hold above zero. |

The figures of `totals` (R29):

| Figure | First side | Stated | The core |
|---|---|---|---|
| `balances <currency>` | `balances[].amount` | `CR3` `-`: its `sum` of the currency. `CR7` `+`: its `sum` of the currency, which may be below zero. | The kept balances of the accounts of the batch in that currency, added up. |
| `on-hold <currency>` | `onHold[].amount` | None. | Their amounts on hold, added up. |

The words of `records` (R30). The word `missing` is written alone: nothing else of such a record can be compared.

| Of | Word | The record differs when |
|---|---|---|
| A customer, an account | `missing` | The package holds it, and the core has no customer or account of that number that this batch took on. |
| A customer, an account | `extra` | This batch took it on, and the package does not hold it. |
| A customer | `kind`, `name`, `taxData` | The core's is another. For `taxData`: the tax number, the chosen rate or the exemption that holds on the business date is another, or one side has tax data and the other has none. |
| An account | `customer`, `product`, `firstOpened`, `unusedSince` | The core's is another. The last is read from the take-on record. |
| An account | `balance`, `onHold` | The kept balance, or the amount on hold, is another amount. Both figures follow the word. |
| An account | `holds` | The holds in place are another number, or one of them has another amount or another stated reason, in their order. |
| An account | `freeze` | One side has an account freeze and the other has none, or it blocks something else, or its stated reason is another. |
| An account | `state` | The account is not `open`. |

The figures of `trial-balance` (R31), for each currency of the control totals. "X" is the opening accrued interest of the accounts of the batch, each rounded as the core rounded it (R24), added up for the GL account or for the currency that the row names.

| Figure | First side | Stated | The core |
|---|---|---|---|
| `gl <GL account number> <side>`, for each GL account that the control totals name or a product names as its interest expense or its interest payable, and that no account stands under | The `amount` of its line of `glBalances`, or `0` | `opening-accrued-interest` `+`: X, for a GL account that a product names as its interest expense or its interest payable. | Its balance on that side. A GL account that the chart does not have differs. |
| `deposits <currency>` | The `amount` of the lines of `glBalances` whose GL account has accounts under it, added up | None. | The balances of the GL accounts of the currency that accounts stand under, with those of the next row, added up. |
| `left-out <currency>` | The `sum` of `CR3` of the currency, from the cleansing report | None. | The balances of the GL accounts of the currency that the control totals do not name, that no account stands under, and that are neither a migration transit account nor named by a product for its interest. |
| `transit <currency> <GL account number>` | `0` | None. | The balance of the migration transit account. |
| `debits <currency>`, `credits <currency>` | `trialBalance[].debits`, `trialBalance[].credits` | `opening-accrued-interest` `+`: X of the currency, on each. | The balances of the GL accounts of the currency whose type is raised on that side, added up, each with its sign: a balance that lies on the other side is below zero, and lowers the sum (CL6 R4). The control report adds its two sums up in the same way (LG5 R14). |

The lines of a reconciliation report (R34), in their order:

| Line | Form | How many |
|---|---|---|
| `reconciliation` | `reconciliation 1` | One, the first. |
| `batch`, `as-at`, `business-date` | `batch <batch number>`, `as-at <date>`, `business-date <date>` | One each. |
| `package`, `extract`, `control-report` | The word and a SHA-256: the name of the package, and the two that its control file gives. | One each. |
| `layer` | `layer <name> <first side> core <passes or fails> <number>`. The first side is `control-totals` or `package`, and for `accrued-interest` it is `package+control-totals`. The number counts the figures that differ and the records that are listed. | Five. The lines of the next five kinds follow the `layer` line that they belong to. |
| `numbers` | `numbers <customers or accounts> <SHA-256 of the control total> <SHA-256 by the core> <agrees or differs>` | Two, in `counts`. |
| `compared` | `compared <customers, accounts or interest> <in the package> <in the core> <number that differ>` | Two in `records`, and one in `accrued-interest`. |
| `differs` | `differs <customer or account> <number> <word>`, with both figures after `balance`, `onHold` and `openingAccruedInterest`, the package's first, and `none` for a figure that the core does not have. | One for each word of each record that differs, in the ordinal order of the numbers. |
| `figure` | `figure <name> <keys> <first side> <stated> <core> <agrees or differs> <difference>`. The keys are those of the tables above. `<stated>` is the changes added up, and the difference is `0` for a figure that agrees. A GL account that the chart does not have has `none` as the core's side and as the difference, and differs. | One for each figure, in the order of the tables, and under one name in the ordinal order of the keys. |
| `stated` | `stated <name> <keys> <by> <change>`. `<by>` is the id of a cleansing rule or `opening-accrued-interest`. | One for each rule, or for the opening accrued interest, that the table names for the figure before it, with the change that it states as one amount, also when that is `0`. A figure whose row says "None" has no such line. |
| `core` | `core subledger <agrees or differs> <number>` and `core interest <agrees or differs> <number>` | Two. |
| `result` | `result <passes or fails>` | One, the last. |

The report of the migration bank, as R28 to R34 give it from what was worked out (R38), with the batch number 1 and a package of form `2`, whose name is `38b389fdbdb73ca6…`. It was confirmed when the verb was built. Lines that are left out are marked `…`.

```
reconciliation 1
batch 1
as-at 2026-12-05
business-date 2026-12-06
…
layer counts control-totals core passes 0
numbers customers 64b30b7a… 64b30b7a… agrees
numbers accounts 342871f8… 342871f8… agrees
figure customers 388 -27 361 agrees 0
stated customers CR8 -27
figure tax-numbers 360 -52 308 agrees 0
stated tax-numbers CR8 -26
stated tax-numbers CR10 -26
figure accounts 473 -48 425 agrees 0
stated accounts CR1 -39
stated accounts CR2 -3
stated accounts CR3 -4
stated accounts CR4 -2
figure accounts-by-currency NZD 388 -36 352 agrees 0
…
figure accounts-in-use SNZD NZD 349 -301 48 agrees 0
stated accounts-in-use SNZD NZD CR5 -301
figure accounts-in-use SNZD-OLD NZD 0 301 301 agrees 0
stated accounts-in-use SNZD-OLD NZD CR5 301
…
figure blocks allActivity 2 6 8 agrees 0
stated blocks allActivity CR6 6
figure blocks credits 6 -6 0 agrees 0
stated blocks credits CR6 -6
figure blocks debits 6 0 6 agrees 0
…
layer totals control-totals core passes 0
figure balances NZD 3942377.215 18085.595 3960462.81 agrees 0
stated balances NZD CR3 -15.12
stated balances NZD CR7 18100.715
figure balances USD 2050182.055 -0.005 2050182.05 agrees 0
…
layer records package core passes 0
compared customers 361 361 0
compared accounts 425 425 0
layer trial-balance control-totals core passes 0
figure gl 1010-NZD debit 3956440.83 0 3956440.83 agrees 0
figure gl 1010-USD debit 2049917.29 0 2049917.29 agrees 0
figure gl 2020-NZD credit 0 1184.94 1184.94 agrees 0
stated gl 2020-NZD credit opening-accrued-interest 1184.94
…
figure gl 5010-NZD debit 4893.53 1184.94 6078.47 agrees 0
stated gl 5010-NZD debit opening-accrued-interest 1184.94
…
figure deposits NZD 3960477.93 0 3960477.93 agrees 0
figure deposits USD 2050182.05 0 2050182.05 agrees 0
figure left-out NZD 15.12 0 15.12 agrees 0
figure left-out USD 0 0 0 agrees 0
figure transit NZD 1090-NZD 0 0 0 agrees 0
figure transit USD 1090-USD 0 0 0 agrees 0
figure debits NZD 3961334.36 1184.94 3962519.3 agrees 0
stated debits NZD opening-accrued-interest 1184.94
…
layer accrued-interest package+control-totals core passes 0
compared interest 425 425 0
figure interest NZD 1186.47 -1.53 1184.94 agrees 0
stated interest NZD CR2 -1.53
figure interest USD 112.01 -1.16 110.85 agrees 0
stated interest USD CR2 -1.16
core subledger agrees 0
core interest agrees 0
result passes
```

### The cleansing report says more

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R35 | **Form `2` of the cleansing report, and of a package.** Three kinds of `named` line get one field more, on the legacy side. A line of `CR1` and a line of `CR4` name the currency of the account after its number, as the extract has it: `named CR1 99-0001-0000045-001 NZD`. A line of `CR5` names, before the product code that the account is taken on under, the product code that the first table of MG2 R25 gives for the account's legacy product, which is the code that the control total counts the account under: `named CR5 99-0001-0000037-000 3.65 4.38 SNZD SNZD-OLD`. The first line of the report is `cleansing-report 2`, and the `form` of a control file is `2` (MG9 R9 and R15). Nothing else of a package changes, and no figure of MG9's section "What a package of the two banks holds" does, but the SHA-256 of the two packages and the size and the SHA-256 of each `cleansing.txt`. The reader of R5 takes form `2` and no other: a package of form `1` is made anew, by `package`, from its extract and its control report. No core holds one. This changes MG9 R9, R15, R16 and R27, and the table of MG2 R36. | MG9 R9, R15, R16 and R22; MG2 R25, R36 and R38; MG roadmap, principle 7 | Tests |

### Tests, what was worked out, cost and documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R36 | **Tests from files.** The reader, the load and the reconciliation are tested in `tests/Migration.Tests`, from packages that the tests write: a helper writes the six files of a package of form `2` from the records and the control totals that a test names, by the tables of MG9 and of R35, and the control file over them. It is the tests' own writer: it shares no code with `Migration.Extract`. **The small package** is one that the helper writes to agree with itself: as at 2026-12-05, six customers, ten accounts under two products in two currencies, with holds, both kinds of account freeze, a balance of zero, an opening accrued interest that rounds down, and the balances of GL accounts that bring both migration transit accounts to zero; with a cleansing report in which each rule that changes a figure names a record; and with control totals that pass. Every test that loads asks for a fresh test database, with the first business date 2026-12-06 and the reference data that the package needs, made by the fixtures of `Testing` (MG3 R33), and runs the four checks of the books after its own assertions (MG3 R34). The layers are tested as domain code where a case needs no database: given control totals, a cleansing report, the records of a package and what the core gave, they give figures. One test goes the whole way from files that the test project holds, a small extract and a control report of made-up customers: `package`, `load` and `reconcile`, which passes. No test of MG5 needs a Fineract or the Fineract stand-in, and none runs the legacy tooling. | MG roadmap, principles 9 and 11; MG9 R26; MG3 R33 and R34; ADR 0001 point 15 | Tests |
| R37 | **A load that stops at every place, and two at once.** One test stops a load of the small package, in pages of three, after each of its calls of the core in turn, from the first to the last, runs it again to the end, and holds the books to those of a load that was never stopped: the same customers, accounts, postings, holds, account freezes, tax data and records, and one record of the batch that has ended. A second test runs two loads of one package at once, and holds the books to the same. A third gives a loaded core a package and a core that differ in each way that a layer can find, one at a time, and holds the report to the one figure or the one record that it expects: a control total that is one too high, for each control total; a rule that states one line less; an account that was credited after the load; a hold that was released; an account freeze that was lifted; tax data that was set anew; a posting to a GL account; and a migration transit account that was left away from zero by a package with one GL balance less. They add no behaviour, and are held to the rules before them. | MG roadmap, section 3, the last paragraph, and closing demo, steps 7 and 8; ADR 0010 points 44 and 46 | Tests |
| R38 | **What a load and a reconciliation of each baseline hold is written here, and held.** The section "What a load and a reconciliation of the two banks hold" says what the two verbs give for a package of each baseline. It was worked out on 2027-01-01, before either verb exists, from the two packages that MG9 made. When the verbs are built, each baseline is packaged anew in form `2`, loaded into a local bank that has the reference data of MG2 R32, and reconciled, and every line is set against that section. Where one differs, either the verb or the section is wrong: the section, and every rule of this spec that was written from the figure, is corrected in the same change, and the user is told. The default bank is loaded first. | MG9 R27, as the pattern; MG roadmap, section 7, row 4 | By hand |
| R39 | **What a load and the first closes cost.** When MG5 has landed, these are measured once, on a developer's machine, and written into row 31 of section 7 of the MG roadmap. One test of `Migration.Tests` runs only when `MYBANK_TEST_MIGRATION_COST` holds `yes`. It writes a package of 50,000 customers and 100,000 accounts, as at 2026-12-30, of which 20,000 bring a day that lies a dormancy period back and 10,000 bring a hold, loads it, reconciles it, and closes 2026-12-31 and 2027-01-01 by runs of EOD. It writes to its output how long each took: the load, by its five kinds of call; the reconciliation; the first close, by its steps, in which every account is accrued for the first time and 20,000 become dormant; and the close of the first day of a month, in which every account is paid and taxed. It asserts that the reconciliation passes and that the checks of the books pass. Also measured, by hand: a load and a reconciliation of the migration bank. The figures were expected to be minutes and not hours, and none is tested. Row 31 has what was seen, at a tenth of this size: a load and the close of the first day of a month are hours at the whole size, because each account costs its own round trips to the database. A step that is too slow is put right by this spec or by an item of its own, as row 31 says. The tax data is set by one transaction for each customer: if that is what a load spends its time on, a use case that sets the tax data of a page is the first thing to add. | MG roadmap, section 7, row 31, and item MG5; PE2 R38 and PE6 R32, as the pattern; ADR 0010, "What is left open" | By hand |
| R40 | **Documents.** [../guides/migration-tool.md](../guides/migration-tool.md) gets the two verbs: the settings; what a core has to hold before a load, with the requests of the reference data in [../guides/using-the-bank.md](../guides/using-the-bank.md); what `load` writes; the refusals and the stops in one table, with what to do about each; what the exit status `3` means for each verb; the lines of the reconciliation report in one table; and that a report is kept outside the repository. [../guides/build-and-test.md](../guides/build-and-test.md) gets the variable of R39. [../operator-routes.md](../operator-routes.md) gets the fifth route that refuses a request id of a taking on. The other documents change as the table at the end of this spec says. | MG roadmap, section 9 | Review |

### What a load and a reconciliation of the two banks hold

Worked out on 2027-01-01 (R38), from the packages of form `1` that MG9 made of the two baselines with the batch number 1, as at 2026-12-05. Form `2` changes no figure below. The core is one that holds the reference data of MG2 R32 and nothing else, with the first business date 2026-12-06. **Confirmed on the same day**, when both verbs were built: each baseline was packaged anew, loaded and reconciled, and every figure of the two tables is what the verbs gave, so nothing here was corrected. The bank of this check was a SQL Server and two hosts of its own, and not the local run. A load of the migration bank that was killed while it set tax data, with 104 of 308 set, went on when it was run again, and its reconciliation report was that of a load that never stopped, byte for byte.

What `load` says, and what the core then holds:

| | The migration bank | The default bank |
|---|---|---|
| `customers` | `361 0`, in one page | `130 0`, in one page |
| `tax-data` | `308 0` | `130 0` |
| `accounts` | `425 0`, in one page, with 30 holds | `158 0`, in one page, with 7 holds |
| `gl-balances` | `7 0` | `6 0` |
| Opening postings of accounts | 414: eleven accounts bring a balance of zero | 153: five bring zero |
| Postings of the kind `accrual` | One, of four lines: NZD 1,184.94 and USD 110.85 | One, of four lines: NZD 439.74 and USD 37.75 |
| Opening accrued interest, as records | 425: every product of the mapping pays interest. Six are of corporate accounts, with zero. | 158 |
| `transit` | `NZD 1090-NZD 0` and `USD 1090-USD 0` | The same |
| Exit status | `0` | `0` |

The figures of the reconciliation. Each agrees, and the report of each bank passes.

| Figure | The migration bank: first side, stated, the core | The default bank |
|---|---|---|
| `customers` | 388, `CR8` -27, 361 | 137, `CR8` -7, 130 |
| `tax-numbers` | 360, `CR8` -26 and `CR10` -26, 308 | 137, `CR8` -7, 130 |
| `accounts` | 473, `CR1` -39, `CR2` -3, `CR3` -4 and `CR4` -2, 425 | 170, `CR1` -12, 158 |
| `accounts-by-currency` | NZD: 388, `CR1` -29, `CR2` -1, `CR3` -4 and `CR4` -2, 352. USD: 85, `CR1` -10 and `CR2` -2, 73 | NZD: 137, `CR1` -9, 128. USD: 33, `CR1` -3, 30 |
| `accounts-in-use` | `CNZD` 3 and 3. `CUSD` 3 and 3. `SNZD` 349, `CR5` -301, 48. `SNZD-OLD` 0, `CR5` +301, 301. `SUSD` 70 and 70 | `CNZD` 3, `CUSD` 3, `SNZD` 125 and `SUSD` 27, each unchanged |
| `blocks` | `allActivity` 2, `CR6` +6, 8. `credits` 6, `CR6` -6, 0. `debits` 6 and 6: five in NZD and one in USD | Each 0 |
| `accounts-on-hold` | NZD 26, USD 4 | NZD 5, USD 2 |
| `balances` | NZD: 3,942,377.215, `CR3` -15.12 and `CR7` +18,100.715, 3,960,462.81. USD: 2,050,182.055, `CR7` -0.005, 2,050,182.05 | NZD 2,421,927.74 and USD 1,755,910.50, each unchanged |
| `on-hold` | NZD 16,614.44, USD 6,567.93 | NZD 11,533.19, USD 6,099.33 |
| `gl 1010-<CUR>`, debit | NZD 3,956,440.83, USD 2,049,917.29 | NZD 2,420,695.73, USD 1,755,827.78 |
| `gl 2020-<CUR>`, credit | NZD: 0, +1,184.94, 1,184.94. USD: 0, +110.85, 110.85 | NZD 439.74, USD 37.75, each stated |
| `gl 2030-<CUR>`, credit | NZD 856.43, USD 56.13 | NZD 261.35, USD 17.51 |
| `gl 5010-<CUR>`, debit | NZD: 4,893.53, +1,184.94, 6,078.47. USD: 320.89, +110.85, 431.74 | NZD: 1,493.36, +439.74, 1,933.10. USD: 100.23, +37.75, 137.98 |
| `deposits` | NZD: 3,960,477.93, which the core holds as 3,960,462.81 on `2010-NZD` and 15.12 on `2040-NZD`. USD: 2,050,182.05 | NZD 2,421,927.74, USD 1,755,910.50 |
| `left-out` | NZD 15.12, USD 0 | Each 0 |
| `transit` | Each 0 | Each 0 |
| `debits`, `credits` | NZD: 3,961,334.36, +1,184.94, 3,962,519.30. USD: 2,050,238.18, +110.85, 2,050,349.03 | NZD: 2,422,189.09, +439.74, 2,422,628.83. USD: 1,755,928.01, +37.75, 1,755,965.76 |
| `interest` | NZD: 1,186.47, `CR2` -1.53, 1,184.94. USD: 112.01, `CR2` -1.16, 110.85 | NZD 439.74, USD 37.75, each unchanged |
| `compared` | Customers 361, accounts 425, interest 425, and none differs | 130, 158 and 158 |

What these rules do not see:

- **A package that a hand changed with its control file.** The load takes it (R8). When it no longer balances, the load says so by its exit status and the reconciliation by its layers. When it still balances, the first three layers find a record that is missing, and nothing finds a name that was changed.
- **A control report that a hand wrote whole** (MG9 R25). The control totals are then the hand's, and the reconciliation differs from the core, or agrees with a lie.
- **A number of the package that the core holds already.** The load finds it at its page, when part of the batch is in the core (R18). The core of a mock run is new, and holds none.
- **A close between two pages**, and a close before the reconciliation. Nothing in the core holds one back (ADR 0010 point 16). The first stops the load for good, and the second has `reconcile` refused. The mock run keeps the order by what it does not do: its core is in fast-forward, it sends no request for a close, and it asks for the reconciliation as soon as the load has ended (MG7 R13). It does not keep an operator from sending one.
- **Business that is booked between a load and its reconciliation.** A credit on the business date of the load makes four layers fail, and the report does not say that it was business and not the load. Nothing is booked there in a mock run.
- **A core that held business before the load.** The layer `trial-balance` reads the books whole, and then differs by what was there. A second batch, and a load into a bank that runs, are CX4's, and that layer changes with them.
- **A customer whom another batch brought.** The core answers the customer as taken on already (MG3 R13), the load goes on, and the layers `counts` and `records` then miss that customer for this batch (CX4).
- **Whether a batch that has ended is whole.** The record says that a load said so. A caller that ends a batch after one page is believed. The load ends one only after every answer of R18's first kind.
- **A taking on that no load asked for.** The takings on do not read the record of a batch (R12), so code that calls them with a batch number that was never begun is not refused. Only the load and the tests call them.
- **An operator named `migration-load`.** Nothing keeps an operator credential from that name, as nothing keeps one from `backend-port`. Nothing decides by the name.
- **Two currencies with one migration transit account**, and a setting that names the settlement account. The chart refuses a GL account of another currency, and nothing else: which GL account is one is the setting's to say (MG3 R7).
- **A chart with two GL accounts that accounts stand under in one currency.** The figure `deposits` holds them together, and does not say which of them a difference is on.
- **Two figures of the layer `trial-balance` whose first side is no control total.** The first side of `left-out` is the sum of `CR3`, which the cleansing report gives and the same transform wrote as the balance that is loaded: alone it shows that the load did what the package says. What `opening-accrued-interest` states is the core's own, added up. Each has its control total elsewhere: `deposits` holds the accounts and what was left out to the legacy bank's GL, and the layer `accrued-interest` holds the sum of the opening accrued interest to the control report.
- **A second legacy core.** The reconciliation knows the eleven cleansing rules of MG2 by their ids. Another mapping has other rules, and its package gets its own table of what each changes (CX4).
- **A package that is larger than memory.** Both verbs hold a package whole, as the legacy side holds an extract.
- **Who may read a reconciliation report.** It holds account numbers and balances, and no name. It is kept outside the repository.

## Domain types

In `Core.Ledger`, in its `Domain` namespace. Each is given values and gives values back.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The name of a package | A text | R9, R10: 64 hexadecimal digits in lower case. It writes its first twelve digits for a log entry. |
| The record of a batch | A batch number, the name of a package, the day as at, when it was begun and by whom, and the same of its end or none | R10, R11: whether it was begun with a package and a day as at that are given, and whether it has ended. |
| The reasons of beginning and of ending a batch | | R10, R11: `otherPackage`, `batchLoaded`, `notTheDayBefore` and `notBegun`, each with what the rule names beside it. |

In `Core.Interest`, in its `Domain` namespace:

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The request id of the tax data that a taking on brings | A customer number | R16: `TKO-T-` and the number, and whether a request id is one of a taking on, by the question of MG3 R20. |

In `Migration`, in a namespace `Domain`, by ADR 0001 point 14: each reaches no file, no database and no clock.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| A package as read | The control file, the records of the four data files in the types of R7, and the cleansing report by its lines | It exists only when R5 to R7 held. Its records are in the order of their files. |
| The control totals, and the cleansing report, as read | The members of MG9's table, and the lines of form `2` | A count is a whole number, and an amount a decimal with the places of its text. A `sum` is the sum of its `named` lines. |
| The pages of a load | The customers, or the accounts, of a package as read | R15: runs of 500 at most, and for accounts of 5,000 holds at most, in the order of the file. |
| What a load needs to find | A package as read, the business date with its state, the chart, the products with the rate sets that hold, and the migration transit accounts of the settings | R14: every lack, or none. |
| What the core gave | The record of the batch, the customers and the accounts of the batch, their tax data, their opening accrued interest, the trial balance, the chart, the products, and what the two comparisons say | Read in one picture. It is given to the layers, which read nothing themselves. |
| A figure | A name, its keys, a first side, the changes that are stated, each by what states it, and the core's side | R27: it agrees when the first side with the changes is the core's side, exactly. |
| What each cleansing rule changes | The table of MG2 R38, as code | R27 to R32: for each figure, the rules that state a change, and its sign. A rule changes no figure that the table does not name. |
| A layer | Its name, its sides, its figures and the records that it lists | R27: it passes when every figure agrees and no record is listed. |
| The reconciliation | The five layers, and what the two comparisons say | R25, R33: it passes when every layer passes and both agree. It writes itself as the text of R34. |

The use cases of R10 and R11, the reads of R12 and R22 to R24, the reader of files, the load and the verb `reconcile` reach a database or a file, and are not domain code.

## Tables

All text is matched exactly, in the binary collation. No column has a default. A day and a business date are a `date`.

### `core.BatchBegun`, new

Owned by `Core.Ledger`. One row for each batch that a load began (R9, R10).

| Column | Type | Null | Holds |
|---|---|---|---|
| `BatchNumber` | `int` | No | The batch number, from 1 to 999,999. The key. |
| `Package` | `nvarchar(64)` | No | The name of the package: the SHA-256 of its control file, in lower case. It is `nvarchar` as every text but a currency code is (CH2 R12). |
| `AsAt` | `date` | No | The day as at. |
| `BegunOn` | Computed, kept | No | The day after `AsAt`: the business date on which the batch was begun. No code writes it. |
| `BegunBy` | `nvarchar(35)` | No | The name of who asked. |
| `BegunAt` | `datetimeoffset` | No | The system time. |

### `core.BatchEnded`, new

Owned by `Core.Ledger`. One row for each batch that ended (R11).

| Column | Type | Null | Holds |
|---|---|---|---|
| `BatchNumber` | `int` | No | The batch. The key. |
| `EndedOn` | `date` | No | The business date on which it ended. With `BatchNumber` a foreign key to `core.BatchBegun` and its `BegunOn`: a batch ends on the business date on which it was begun. |
| `EndedBy` | `nvarchar(35)` | No | The name of who asked. |
| `EndedAt` | `datetimeoffset` | No | The system time. |

### The script

`0033_batches.sql`, as it was built. The spec first had `Package` as `char(64)`, which CH2 R12 keeps for a currency code: a text of any other kind is `nvarchar`. It was corrected with the script, on 2027-01-01.

```sql
-- owner: Core.Ledger
-- The record of a batch (MG5; ADR 0010 points 42 and 43): that a load began to bring a package into the core, as at which day and
-- with which package, and that it ended. Each row is written once, and none is ever updated or deleted.

CREATE TABLE core.BatchBegun
(
    BatchNumber int NOT NULL,
    Package nvarchar(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
    AsAt date NOT NULL,
    BegunOn AS DATEADD(day, 1, AsAt) PERSISTED NOT NULL,
    BegunBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    BegunAt datetimeoffset NOT NULL,
    CONSTRAINT PK_BatchBegun PRIMARY KEY (BatchNumber),
    CONSTRAINT UQ_BatchBegun_BatchNumber_BegunOn UNIQUE (BatchNumber, BegunOn),
    CONSTRAINT CK_BatchBegun_BatchNumber CHECK (BatchNumber >= 1 AND BatchNumber <= 999999),
    CONSTRAINT CK_BatchBegun_Package CHECK (DATALENGTH(Package) = 128 AND Package NOT LIKE N'%[^0-9a-f]%'),
    CONSTRAINT CK_BatchBegun_BegunBy CHECK (DATALENGTH(BegunBy) > 0)
);

CREATE TABLE core.BatchEnded
(
    BatchNumber int NOT NULL,
    EndedOn date NOT NULL,
    EndedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    EndedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_BatchEnded PRIMARY KEY (BatchNumber),
    CONSTRAINT FK_BatchEnded_BatchBegun FOREIGN KEY (BatchNumber, EndedOn) REFERENCES core.BatchBegun (BatchNumber, BegunOn),
    CONSTRAINT CK_BatchEnded_EndedBy CHECK (DATALENGTH(EndedBy) > 0)
);

DENY UPDATE, DELETE ON core.BatchBegun TO core_module;
DENY UPDATE, DELETE ON core.BatchEnded TO core_module;
```

No other table gets a column. `core.CustomerTakenOn` and `core.AccountTakenOn` hold a batch number as before, with no foreign key to these two (R12).

## Routes and wire shapes

MG5 adds no route to the outward contract, and changes nothing under `docs/contracts/`. It adds no health check and no field of one.

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). MG5 adds none: no route begins or ends a batch, reads one, or gives what a batch took on.

**A request id of a taking on.** `POST /operator/core/customers/{customerNumber}/tax-data` answers `400`, with the message of an invalid field, for a `requestId` that begins with `TKO-`, and writes nothing (R16). The route is otherwise as PE4 R25 has it. Tax data that a load set is read like any other, by `GET /operator/core/customers/{customerNumber}/tax-data`: its record names `migration-load` as who set it.

## Test list

The tests of the two verbs, of the reader and of the layers are in `tests/Migration.Tests`. The tests of the record of a batch are in `tests/Core.Ledger.Tests`, of the reads in `tests/Core.Accounts.Tests` and `tests/Core.Interest.Tests`, of the script in `tests/SchemaApplicator.Tests`, and of form `2` in `tests/Migration.Extract.Tests`. Every test that loads uses the small package unless it says otherwise, a fresh test database with the first business date 2026-12-06 and the reference data of the package, and the settings `Migration__TransitAccounts__NZD` and `Migration__TransitAccounts__USD` with `1090-NZD` and `1090-USD`. The R of each heading is the rule that the tests hold.

### R1 to R4 The projects, the verbs, the settings and the start-up check

- The architecture test passes: `Migration` references the seven projects of R1 and `Migration.Extract`, and no other. A literal that holds `fineract` in `Migration` still fails the check of CH9 R6.
- `load` with no argument and with two, and `reconcile` with one and with three: each exits with `2`, and standard error names every verb. `extract`, `profile` and `package` are carried out as before.
- With `ConnectionStrings__Core` not set; with `Bank__TimeZone` not set, and with `Mars/Olympus`; with `Core__Eod__StartTime` as `25:00`; with no `Migration__TransitAccounts__` variable, with one for `nzd`, and with one whose value is no GL account number; with `ConnectionStrings__Owner` set: each exits with `2`, the message names the variable, and no output holds a value of one. Nothing was read and nothing was connected to.
- On a database whose journal lacks the last script, and on one that has a script more: each verb exits with `1`, and the package was not read.
- As the module login of `core`, with the settings right: the verb goes on to read the package.

### R5 to R8 A package as it is read

The first group is the reader, given a folder. The last test runs `load`.

- The small package is read: its customers, accounts, GL balances and products in the types of R7, its cleansing report and its control totals.
- **The files.** Each of these is refused, and the message names the file: a folder with no `control.json`; one with a seventh file; one without `products.jsonl`; a control file of form `1`, and one with a member more; a data file with one byte changed, and one with a line taken off, each with the control file as it was.
- **The lines.** Each of these, with the control file made anew over it, is refused with the file, the number of the line and the member: a member that is missing; two members in another order; a member more; a balance written as a JSON number; an amount `7970.950000`; a date `2026-12-5`; two lines in another order; one account number twice; a `rule` line whose number is not that of its `named` lines; a `sum` line that is not the sum of its lines; a line of `CR5` with four fields; a control total `customers.count` written as a text.
- **The core's types.** Each of these is refused in the same way: a customer number `C100001`; a kind `trust`; a name of 141 characters; a tax number `136410133`, which fails; a person with the chosen rate `28`; an account number whose check digit is wrong, and one of the rule's own serials; a currency `XXX`; a balance of `-1`, and one of `10.005`; an opening accrued interest with nine decimal places; a hold of `0`; a freeze that blocks `credits`; a GL account type `memo`; a GL balance of `0`.
- **The records to each other.** An account whose customer is not in `customers.jsonl`; an account whose product code is not in `products.jsonl`; one in USD under a product that `products.jsonl` has in NZD; a product code that no account names; holds of 0.01 more than the balance; 5,001 holds on one account; a first opening day after `asAt`; one GL account number twice.
- No message of a refusal holds the name, the tax number or the line of the customer that it is about.
- **Nothing is compared** (R8). The small package with control totals that say five customers more, and with a cleansing report that names an account which the package also brings, is read.
- `load` of a package with one byte of `accounts.jsonl` changed exits with `1`, and the core holds no customer, no posting and no record of a batch.

### R9 to R12 The record of a batch

In `SchemaApplicator.Tests`, as the module login:

- The script is applied after `0032`, and the journal has it. The check of who names which table passes.
- A row of each table is written. A second row of one batch number is refused, in each. An `UPDATE` and a `DELETE` of each are refused.
- Each of these is refused: a batch number of 0 and one of 1,000,000; a package of 63 digits, one with a capital letter, and one with `g`; a row of `core.BatchEnded` for a batch that was not begun; one whose `EndedOn` is the day as at, and one whose `EndedOn` is two days after it.

In `Core.Ledger.Tests`, on a database whose business date is 2026-12-06:

- Beginning batch 1 as at 2026-12-05: **begun**. The read gives the package, the day as at, 2026-12-06, who asked, and that it has not ended.
- The same again: **already begun**, and nothing is written. With another package, and with the same package as at 2026-12-04: `otherPackage`.
- As at 2026-12-04, for a batch that is not there: `notTheDayBefore`, with the business date. While the date is closing: "try again later". In a core with no business date: "try again later".
- Ending batch 1 with its package: **ended**, and the read gives the business date, who asked and when. Again: **already ended**. With another package: `otherPackage`. A batch that was not begun: `notBegun`.
- Beginning batch 1 again, after it ended: `batchLoaded`, with 2026-12-06, also after a close.
- A batch that was begun on 2026-12-06 and has not ended, once the business date is 2026-12-07: beginning it answers `notTheDayBefore`, and so does ending it.
- Two requests at once to begin one batch with one package: one row, and the answers are **begun** and **already begun**. With two packages: one is begun, and the other is refused, `otherPackage`.
- A customer is taken on under batch 7, which was never begun: taken on (R12).
- The read of a batch that is not there says so.
- A refusal with `otherPackage` logs a warning, and no entry holds more than twelve digits of a package.
- The model of `Core.Ledger` agrees with the database.

### R13, R15, R17, R20, R21 The load

- `load` of the small package exits with `0`. Standard output has the lines of R21 in their order, with `batch begun`, `customers 6 0`, the number of customers with tax data and `0`, `accounts 10 0`, the number of GL balances and `0`, `batch ended`, and `transit NZD 1090-NZD 0` and `transit USD 1090-USD 0`.
- The core then holds what the package says: each customer with its kind and its name, taken on under batch 1; each account with its customer, its product, the opening date 2026-12-06, its balance, its holds in their order, its account freeze, its opening accrued interest and the day that it brought; one opening posting for each account with a balance above zero, and none for the one with zero; one opening posting for each GL balance, on the side of its type; and one posting of the kind `accrual` for each page of accounts. Every posting says that `migration-load` asked for it.
- The trial balance balances, each migration transit account holds zero, and the comparison of the subledger with the GL and the comparison of interest agree.
- With pages of three: the customers come in two pages and the accounts in four, in the order of the files, and the books are the same but for the postings of the kind `accrual`, of which there are four.
- A package with 501 customers and 501 accounts is loaded in two pages of each, of 500 and of one, with a posting of interest for each page of accounts, and its reconciliation passes.
- A package with 501 customers makes two pages of customers, and one with 500 makes one. A package whose first 300 accounts bring 5,000 holds and whose next brings one makes a page of 300.
- A package whose `gl-balances.jsonl` holds a liability with a balance below zero: the posting debits the liability.
- **A package that does not balance.** The small package with one GL balance taken out, and the control file made anew: `load` exits with `3`, `batch ended` is written, and the line `transit NZD` holds the amount that is missing. Nothing was posted to bring it to zero.
- No line of either output holds a name, a tax number, a stated reason or a balance of an account. A warning that the core logs is on standard error, and an entry of level `Information` is on neither.
- Nothing is written before the batch is begun: a load that is refused by R14 leaves no record of a batch.

### R14 What a load needs to find

Each case below, alone, exits with `1` and leaves the core with no record of a batch. The message names what the case names.

- A core with no business date. One whose business date is 2026-12-07, and one whose business date is 2026-12-05: both dates are named. One whose date is closing.
- A product of the package that the core lacks; one that the core has in another currency; one whose rate set of the business date has another rate; one with two tiers; one that pays no interest, named with a rate.
- A product that the package names with no rate, under which an account brings an opening accrued interest of 0.01, and which pays no interest.
- A product whose rate was changed from 2026-12-07 on, and holds the package's rate on 2026-12-06: the load goes on.
- A GL account of `gl-balances.jsonl` that the chart lacks; one of another type; one of another currency; one that accounts stand under.
- No setting for USD beside an account in USD with a balance; a setting that names a GL account that the chart lacks, one of another currency, one that accounts stand under, and one that `gl-balances.jsonl` brings a balance for.
- No setting for USD beside a package whose accounts in USD all bring zero and that has no GL balance in USD: the load goes on.
- **Every lack is listed.** A core that lacks two products and one GL account gives three lines.
- A core that holds a customer and an account of its own, with numbers that the core issued: the load goes on.

### R16 Tax data

- After a load, each customer whose record has tax data has one tax data record, from 2026-12-06, with the tax number, the chosen rate and the exemption of the package, set by `migration-load` under `TKO-T-` and its number. A customer whose record has none has no tax data record.
- Domain, in `Core.Interest.Tests`: `TKO-T-C000123`, and that it is a request id of a taking on.
- `POST /operator/core/customers/{customerNumber}/tax-data` with the request id `TKO-T-C000123`, and with `TKO-1`, answers `400` and writes nothing. It takes `TKO` and `XTKO-1`.

### R18, R19, R37 Stops, a batch that comes twice, and two at once

- **A number in use.** A core in which an operator opened a customer under another name, by hand in the test's database, with a customer number of the package: `load` exits with `1`, standard error names the customer and `customerNumberUsed`, the other customers of the page are taken on, no account is asked for, and the batch is begun and has not ended.
- **A date that moved on.** A load that is stopped after its page of customers, and a close of 2026-12-06: run again, it exits with `1`, with `notTheDayBefore`.
- **A core that takes no business.** While the date is closing, `load` exits with `1` and says so. Run again when the date is open, it ends.
- **The same package again**, after a load that ended: `1`, with `batchLoaded`, and no page was asked for. The same once 2026-12-06 is closed, and then another package under the number: `otherPackage`. Neither says `notTheDayBefore`.
- **A package that does not balance, loaded again.** The load is killed once the batch has ended, and has said nothing of the migration transit accounts. The same load again: `3`, with `batchLoaded` and the line `transit NZD` with the amount that is missing. Without the variable for USD: the same, and no line for USD. A package that balances: `1`, and both lines hold zero.
- **Another package under the same batch number**, after a load that ended and after one that stopped: `1`, with `otherPackage`, and nothing of it was written.
- **A load that goes on.** A load that was stopped after two of four pages of accounts, run again: `batch going-on`, `customers 0 6`, `accounts 4 6`, and it exits with `0`.
- The three tests of R37: a stop after each call in turn; two loads at once; and a reconciliation of each difference.

### R22 to R24 What a batch took on

- The customers of batch 1, 4 at a time: three pages, in the ordinal order of the numbers, each with its kind and its name. A customer that the core opened, and one of batch 2, are in none. The customers of a batch that brought none: an empty list.
- The accounts of batch 1: each with what R23 lists. An account whose hold was released since gives the holds that are in place. One with two holds gives them in the order in which they were placed. A size of 0 and one of 1,001 throw.
- The opening accrued interest of a list of account ids: for one with 13.16, the amount, the money 13.16 and 2026-12-05; for one with 0.005, the money 0.01; for one with 0.004, the money 0.00; nothing for an account that the core opened, and nothing for one under a product that pays no interest. 1,001 ids throw.
- Each read, given a picture that was made before a credit, gives the balance of before.

### R25 to R34 The reconciliation

The first group is the layers as domain code, given the small package and what a core gave. The second runs the verb.

- **Each figure of each table**, with the small package and a core that holds it: it agrees, with the first side, the changes and the core's side that the test names. The small package has a record for each rule that changes a figure, so no change of the tables is zero in every test.
- **`counts`.** An account that `CR2` and `CR3` both name is counted once, under `CR2`. The SHA-256 of the numbers is that of the control total when the core gives the customers that were brought and `CR8` names the others, and is another when one number is missing.
- **`accounts-in-use`.** With two lines of `CR5` from `SNZD` to `SNZD-OLD`: the figure of `SNZD` has `-2` and that of `SNZD-OLD` has `2`, beside a first side of `0`.
- **`blocks`.** The three figures are there for a package with no block.
- **`trial-balance`.** A GL account that the control totals name with `debit` and whose balance in the core is on the credit side has a core's side below zero. An interest payable that the control totals name with an amount has that amount and X. A GL account that the control totals name and the chart lacks differs.
- **No tolerance.** A core's side of `0.001` more differs, by `0.001`.
- **The verb.** `reconcile` after a load of the small package exits with `0`. The report has the lines of R34 in their order, every figure agrees, the five layers pass, and standard output ends with `reconciliation passes`.
- **The same report.** Two reports of one core are the same, byte for byte. A second fresh database, loaded with the same package, gives the same report.
- The report holds no name, no tax number and no stated reason of the package, and none of the three paths.
- **Refused**, each with `1` and no file written: a batch that was begun and has not ended; a batch that was never begun; a package whose name is not that of the record; a core whose business date is 2026-12-07; a `<file>` that exists; one in a folder that does not exist; one in a working tree of git; one in the folder of the package.
- `reconcile` writes nothing: the checks of the books pass after it, and the database holds the rows that it held.
- **A package that does not balance** (the test of R20): `reconcile` exits with `3`. The layer `trial-balance` fails, with the figure `transit NZD` and the figures `debits NZD` or `credits NZD` differing by the amount that is missing, and the other layers are written.
- The third test of R37, for each difference: the exit status is `3`, the layer that the test names fails with the figure or the record that it names, and every other figure agrees.
- **The core's own comparisons.** With a balance row set by hand to another kept balance: `core subledger differs 1`, the report is written, and the result fails.

### R35 Form `2`

In `tests/Migration.Extract.Tests`, with MG9's small extract and small report:

- The first line of `cleansing.txt` is `cleansing-report 2`, and the `form` of `control.json` is `2`.
- A closed account in USD that holds nothing: `named CR1 <account number> USD`. A pending account in NZD: `named CR4 <account number> NZD`.
- An account at 3.65 on `SNZD` at 4.38: `named CR5 <account number> 3.65 4.38 SNZD SNZD-OLD`.
- The lines of `CR2`, `CR3` and `CR6` to `CR11` are as they were.

### R36 The whole way

- From the small extract and the control report that the test project holds: `package` exits with `0`, `load` of its package with `0`, and `reconcile` with `0`. The report passes, and its figure `customers` has the count of the control report as its first side.

### R38 to R40

No automated test but the one of R39, which runs when it is asked for. R38 is shown by hand, in the last step of the build, with the extracts and the control reports of the two baselines that are kept outside the repository:

1. The default bank. `package`, into a new folder: `control.json` has the form `2`, and each number of records and each `rule` line is what MG9's section says.
2. A local bank on the new core is reset and started in fast-forward. An operator sets the first business date 2026-12-06 and makes the reference data of MG2 R32, by the requests of the guide, at the rates of the default bank.
3. `load`. Its lines are set against the first table of "What a load and a reconciliation of the two banks hold", and it exits with `0`.
4. `reconcile`. It exits with `0`, and each figure of the report is set against the second table.
5. `load` again: `1`, with `batchLoaded`. One byte of a copy of `accounts.jsonl` is changed, on a bank that was reset: `load` exits with `1` and names the file.
6. A proof run is asked for, by its route: the books agree. The read of an account that brought a hold gives its take-on record and its hold.
7. The business date is closed, and `reconcile` is run again: `1`.
8. The migration bank: the steps 1 to 4, with `SNZD` at 4.38 and with `SNZD-OLD`. The times of `load` and of `reconcile` are noted (R39).
9. A load of the migration bank is killed while it sets tax data, and run again: it says `batch going-on`, and the reconciliation passes.
10. A figure that differs is corrected as R38 says.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/` or under `docs/contracts/`.

1. **Form `2` of the cleansing report and of a package** (R35), in `Migration.Extract`. Red, then green. MG9 R9, R15, R16 and R27 and the table of MG2 R36 change in the green commit.
2. **A package as it is read: the files and the lines** (R5, R6, R8). The reader, with no type of the core yet. Red, then green.
3. **A package in the core's words** (R1, for the references; R7). The architecture test changes in the red commit. Red, then green. MG4 R1 changes in the green commit.
4. **The record of a batch** (R9 to R12). The red commit has the script and the model. Red, then green.
5. **What a batch took on, as the core gives it** (R22 to R24). Red, then green.
6. **The request id of the tax data that a taking on brings, and the route that refuses it** (R16, for the two). Red, then green.
7. **The verbs, the settings, the start-up check, and what a load needs to find** (R2 to R4, R13 for its first three steps, R14). `load` writes nothing yet: its tests assert the exit codes, the refusals, and that the core is as it was. Red, then green. MG4 R5 changes in the green commit.
8. **The load** (R13, R15 to R18, R20, R21). Red, then green.
9. **A load that stopped, a batch that comes twice, and two at once** (R19, and the first two tests of R37). The tests, which pass when they are written, if the steps before did what they say: they add no behaviour.
10. **The layers `counts` and `totals`** (R26 to R29), as domain code. Red, then green.
11. **The layers `records`, `trial-balance` and `accrued-interest`** (R30 to R32), as domain code. Red, then green.
12. **The verb `reconcile`, the core's own comparisons, and the report** (R25, R33, R34, and the third test of R37). Red, then green.
13. **The whole way** (R36). The test, which passes when it is written, with the files that it reads.
14. **Wiring: how to work** (R38 to R40). The guides, the ten steps shown by hand with the figures set against this spec, and the measurement of R39, with its test.

Packages used: none that the projects do not have. `Migration` gets what composing the core needs through `Platform`.

MG5 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "Record of a batch" and "Reconciliation report". |
| With this spec | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md) | Section 7, rows 23, 25 and 31: what this spec proposes. Section 8, and the tracking table. Section 9: the documents that this spec names and the roadmap did not. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0010-what-a-migration-brings-into-the-new-core.md](../adr/0010-what-a-migration-brings-into-the-new-core.md), [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments, and [../adr/README.md](../adr/README.md) | ADR 0010 points 14, 16, 23 and 42 to 44, and "What is left open": that an operator sets the first business date before a load; the record of a batch, that it is the first thing a batch writes, and what "ended" says; what a load says of a migration transit account that is not at zero; and that a reconciliation is refused once the date of the load is closed. ADR 0002 points 10, 13 and 21, and Consequences: the login and the start-up check of the migration tool, and two more tables that are written once. ADR 0001 points 5, 27 and 36: what `Migration` references, and the use cases and reads of the core that a load and a reconciliation call. ADR 0003 point 24 and Consequences: who sets the first business date of a core that is loaded. |
| When this spec is accepted | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md), [../README.md](../README.md) | Section 7, rows 23 and 25, as decided. The tracking table. "Current work". |
| Step 1 | [mg9-transform-and-package.md](mg9-transform-and-package.md), [mg2-data-profiling-and-the-mapping-spec.md](mg2-data-profiling-and-the-mapping-spec.md), [../guides/migration-tool.md](../guides/migration-tool.md) | MG9 R9, R15 and R16, the tables of the lines, the examples, and R27 with the SHA-256 of the two packages: form `2`. MG9's table "The control totals": what each is set against, as R28 to R32 have it. The table of MG2 R36: what `CR1`, `CR4` and `CR5` name. The lines of the cleansing report in the guide. |
| Step 3 | [mg4-the-extract.md](mg4-the-extract.md), [sk1-solution-and-reference-checks.md](sk1-solution-and-reference-checks.md) | MG4 R1: what `Migration` references since MG5, and that it has the ASP.NET Core framework with the core projects. SK1 R7: the references. |
| Step 4 | [mg3-the-load-path-in-the-new-core.md](mg3-the-load-path-in-the-new-core.md), [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | MG3 R5 and "It leaves these to later items": that `Core.Ledger` keeps the record of a batch, and that the takings on do not read it. CL3, "CL3 leaves these to later items": two more use cases of the ledger that post nothing. |
| Step 5 | [mg3-the-load-path-in-the-new-core.md](mg3-the-load-path-in-the-new-core.md) | MG3 R29 and "Tables": the three reads of what a batch took on, and the two indexes that they read by. |
| Step 6 | [pe4-rwt-and-what-is-reported-to-inland-revenue.md](pe4-rwt-and-what-is-reported-to-inland-revenue.md), [mg3-the-load-path-in-the-new-core.md](mg3-the-load-path-in-the-new-core.md), [../operator-routes.md](../operator-routes.md) | PE4 R13 and R25: the request id of tax data that a taking on brings, and the route that refuses it. MG3 R20: the fifth form, and the fifth route. |
| Step 7 | [mg4-the-extract.md](mg4-the-extract.md), [mg2-data-profiling-and-the-mapping-spec.md](mg2-data-profiling-and-the-mapping-spec.md), [mg9-transform-and-package.md](mg9-transform-and-package.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md), [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md) | SK3 R1: the form of the start-up check for `core` alone. MG4 R1 and R5: what the command hands on, the fourth and the fifth verb, and the exit status `3`. MG2 R31, R32 and R34: what a load refuses of a core's reference data, and that it holds a product's rate. MG9 R14: what a load does with `products.jsonl`. CL1 R10: that the first business date of a core that is loaded is set before its reference data. |
| Step 8 | [mg3-the-load-path-in-the-new-core.md](mg3-the-load-path-in-the-new-core.md), [mg9-transform-and-package.md](mg9-transform-and-package.md) | MG3 R7, R24 and "What these rules do not see": how a load names the migration transit accounts, its pages, and what it says of a batch that does not balance. MG9, "MG9 leaves these to later items": the load, as built. |
| Step 12 | [mg2-data-profiling-and-the-mapping-spec.md](mg2-data-profiling-and-the-mapping-spec.md), [mg9-transform-and-package.md](mg9-transform-and-package.md), [cl6-the-subledger-against-the-gl-and-the-trial-balance.md](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) | MG2 R38: the layers that set each figure, by their names. MG9 R24 and R25: where a package is set against its control totals. CL6 R7: one more caller of the comparison. |
| Step 14 | [../guides/migration-tool.md](../guides/migration-tool.md), [../guides/build-and-test.md](../guides/build-and-test.md), [../guides/using-the-bank.md](../guides/using-the-bank.md) | What R40 lists. |
| When MG5 lands | [../glossary.md](../glossary.md), [../overview.md](../overview.md) | "Load", "Migration reconciliation", "Batch number", "Migration tool", "Migration transit account", "Cleansing report", "Package", "Control totals", "Record of a batch" and "Reconciliation report", as built. Sections 4.6 and 4.7 of the overview: that a load and a reconciliation are built. |
| When MG5 lands | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md), [../README.md](../README.md) | Section 7, rows 23 and 25, with what was built, and row 31, with what was measured. The tracking table, and "Current work". |
