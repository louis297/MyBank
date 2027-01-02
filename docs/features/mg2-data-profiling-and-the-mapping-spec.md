---
title: "MG2: Data profiling and the mapping spec"
status: accepted
language: en
created: 2026-12-31
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/mg-migration.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0010-what-a-migration-brings-into-the-new-core.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg3-the-generator.md
  - docs/features/lg5-control-reports.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/pe1-products.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/pe7-the-dcs-single-customer-view.md
  - docs/features/mg4-the-extract.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg9-transform-and-package.md
  - docs/guides/migration-tool.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
  - docs/features/mg7-the-mock-run-by-one-command.md
---

# MG2: Data profiling and the mapping spec

The fourth item of the [MG roadmap](../roadmaps/mg-migration.md), and the first that reads an extract. It stands on [MG4](mg4-the-extract.md) for the files of an extract and for what a reader checks first, on [MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) for the bank that is read, on [ADR 0010](../adr/0010-what-a-migration-brings-into-the-new-core.md) points 1 to 3, 21, 22, 24, 26, 31, 32, 34 and 35 for what a migration brings, on [ADR 0004](../adr/0004-money-currency-and-rounding.md) points 16 and 17 for an amount that a package may not hold, on [CL2](cl2-customers-and-accounts.md), [CL5](cl5-holds-account-freezes-and-account-states.md), [PE1](pe1-products.md), [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) and [PE5](pe5-dormancy-and-other-end-of-day-rules.md) for what the new core holds of a customer, an account, a product, tax data and an account that nobody uses, and on [LG6](lg6-verifying-fineracts-behaviour.md) for what Fineract's figures mean.

## Summary

Until now nobody has looked at what an extract holds. MG2 does two things. It builds the second verb of the migration tool, which reads an extract and writes down what is in it: the data profile. And it writes, from what that profile found in the two banks, the mapping spec: how each field of the legacy bank becomes data of the new core, and what is done about each kind of dirty data.

It adds:

- the verb `profile <extract> <file>`, on the legacy side of the migration tool. It reads the files of an extract and nothing else, and writes **the data profile**: a text in a fixed form;
- the one reader of an extract, which holds the files to their manifest before it reads a record. The transform uses it too ([MG9](mg9-transform-and-package.md));
- what a data profile holds: the number of records of each file; for each member how often it is empty and which values, dates, amounts or shapes it has; and twenty-five **findings**, each with the records that it was found on;
- the legacy side's own reading of a customer number, an account number and a tax number;
- what the data profile found in the migration bank and in the default bank, written down as it was seen on 2026-12-31;
- **the mapping spec**: member by member, what becomes of a customer, an identifier, an account, a hold, a block, a balance, a figure of interest, a product and a GL account;
- eleven **cleansing rules**, `CR1` to `CR11`, each with what it does, what it counts and what it names;
- the reference data that a core has to hold before the migration bank is loaded into it;
- that the legacy bank has left the new core's serials free.

It builds the profile, and it writes the mapping. It builds no transform, no package, and nothing in the new core. It has no schema script, no route and no setting, and it changes nothing under `legacy/`.

It makes the choices the roadmap left to it (MG roadmap, section 7).

| Row | Choice | Rule |
|---|---|---|
| 16 | Reference data is not migrated, as suggested. An operator makes the chart and the products before the load. The mapping says which product and which GL account each of the legacy bank's becomes, and what each has to be. | R30 to R32 |
| 16 | **An account keeps the rate that it has.** The roadmap suggested that a product whose rate changed brings the rate that holds on the first business date. That was written before it was seen that Fineract gives a changed rate only to accounts that are opened afterwards (LG6 R74). On `D` the product `SNZD` says 4.38%, and 301 of its active accounts earn 3.65% and will go on earning it. In the new core a rate is its product's. So such an account is taken on under a second product, `SNZD-OLD`, which pays the rate that the account has. The other way is one product and one rate for all, by a cleansing rule: every such customer would then be paid another rate from the day of the migration, by the migration's doing. | R25, `CR5` |
| 17 | As suggested. An entity is an organisation and every other customer a person, and the name is one text. A customer with no account that is taken on is left out. One person who is a customer twice stays two customers. The data profile lists whom it suspects, by two kinds of evidence: the same tax number, and the same name. | R14, R22, `CR8`, `CR11` |
| 18 | An account is taken on when the legacy bank holds it as active, and it is then `open`. A closed account is left out. So is an application that was never approved: the new core has no such state. The numbers of both stay unused, because the new core issues none of the legacy bank's serials. A hold that is in place is taken on as a hold. A block on debits and a block on all activity become the account freeze of the same kind. A block on credits alone, which the new core does not have, becomes an account freeze on all activity. | R21, R24, R27, `CR1` to `CR4`, `CR6` |
| 18 | **A closed account that holds a balance** is left out, and its balance is brought as a liability of the bank, on a GL account of its own, so that the migration transit account comes to zero and the money is not lost (ADR 0010 point 24). | `CR3` |
| 18 | **A balance that the account's transactions do not give is taken from the transactions.** Both impossible states are such a balance. Three of Fineract's own records say the same: the transactions, the GL, and what Fineract itself makes of the balance the next time it books on the account (LG6 R83). One column says otherwise. The other way is to take the balance as it stands, below zero too, and to book what is then missing against a suspense account. No account is brought with a balance below zero. | R26, `CR7` |
| 20 | Tax data is made from what the legacy bank holds, as suggested. A person with a tax number that passes gets that number and a chosen rate of 17.5, which is the rate that the legacy bank withheld at. An organisation with such a number gets the number, and no chosen rate. A number that is spelled with hyphens is read without them. A customer with no number, with one that fails, or with a text gets no tax data, and the tax rule then says 45%. | R23, `CR9`, `CR10` |
| Item MG2 | The legacy side reads the bank's numbers by code of its own: it may not reference the core projects, and a cleansing rule has to know whether a tax number passes. The new core reads each number again when a load brings it. | R9 to R12 |
| Item MG2 | The data profile holds no name and no tax number. Of a text it gives the lengths and the shapes. | R7, R8 |
| Item MG2 | The data profile decides nothing. It leaves no record out, changes none, and is written whatever it finds. | R18 |
| Item MG2 | The mapping spec is part of this spec, and not a document of its own. | R20 |
| "Left to MG2" | The legacy bank has left the new core's serials free: its highest customer number is `C000388`, and the highest serial of its account numbers is `000425`. | R33 |

One choice was the user's. The user decided it on 2026-12-31, when this spec was accepted, as the roadmap suggested:

| Row | Decided by the user | Rule |
|---|---|---|
| 29 | The migration changes nothing about the corporate products. A corporate account is taken on under `CNZD` or `CUSD`, which pay interest in the new core and paid none in the legacy bank. It brings an opening accrued interest of zero and earns from the business date of the load. Its customer, an organisation with a tax number, is taxed at 28%. The other way was a rate of zero for the two corporate products of a core that is loaded. It would have changed R32 alone, and nothing of the mapping. | R25, R32 |

MG2 leaves these to later items:

- carrying the mapping out: the transform, and the file in which a package says what each cleansing rule did. [MG9](mg9-transform-and-package.md) has built both. This spec says what each rule counts and names, and not the form of that file;
- what the new core offers a load: taking on a customer and an account, the migration transit account with its number and its type, the posting kind of an opening posting, and the records of a hold and of an account freeze that an account came with. [MG3](mg3-the-load-path-in-the-new-core.md) has built it. R34 says what the mapping needs of it;
- the files of a package and the names of their members, and which figures of the control report a batch takes, which MG9 has decided and built (its R9 to R17 and R22; MG roadmap, section 7, rows 23 and 24);
- the load, what it refuses of a core's reference data, and the migration reconciliation (MG5; rows 16 and 25). R38 gives what each cleansing rule changes of a figure;
- how a mock run makes the reference data of R32, which [MG7](mg7-the-mock-run-by-one-command.md) has built (MG7 R11 and R12);
- the parallel run and its allowed difference rules, which [MG8](mg8-the-parallel-run.md) has built. This spec makes three things that it meets: customers who are taxed at 45% by one core only (`CR10`), by the rule `AD4`; accounts whose balance was taken from their transactions (`CR7`), which the legacy bank puts right before the run (MG8 R11); and accounts that the first close makes dormant (R29), by the rule `AD8`;
- merging two customers into one: not planned (MG roadmap, section 6);
- a second set of legacy data, which gets a mapping spec of its own (CX4).

## Rules

The words of MG4 and of MG6 hold here: the migration tool, the legacy side, an extract, a record, its key, `D`, the open date, a figure of interest, an amount as text, the migration bank, the default bank, a baseline, a tax number that passes. A member of an extract is named as MG4's tables name it. Words added below.

- **The data profile** is the text that the verb `profile` writes (R5). To profile an extract is to make it.
- A **member** is one named part of a record, such as `accountBalance` (MG4 R24). It is **empty** in a record where it is `null`, a text of no characters, or, for `accountingMappings`, an object with no pair.
- The **shape** of a text is what R7 makes of it.
- A **finding** is one thing that the data profile looks for, named by a word (R13). A record is **found** when the finding holds for it.
- An account is **active**, **closed** or **pending** when its `status` is `savingsAccountStatusType.active`, `savingsAccountStatusType.closed` or `savingsAccountStatusType.submitted.and.pending.approval`.
- **What an account's transactions give** is the sum of R16.
- A **hold in place** is a record of `transactions.jsonl` of the type `onHold` whose `released` is `false` and whose `reversed` is `false` (MG4 R19).
- A customer or an account is **brought** when a package holds it, and an account that is brought is **taken on** by the new core (glossary, "Taking on"). It is **left out** when a cleansing rule says that the package does not hold it.
- **The business date of the load** is the open date: the day after `D` (ADR 0010 point 13).
- An amount is written in a data profile, and in this spec's examples of one, as a decimal with the zeros at its end taken off, and with no point when it is whole: `-344.54`, `4919.204`, `0`.

### The verb, and an extract as it is read

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The verb `profile`.** The migration tool gets a second verb: `dotnet run --project src/Migration -- profile <extract> <file>`. `Migration.Extract` offers it beside `extract` (MG4 R1 and R2), and nothing of `Migration` changes but the verbs that it writes for wrong arguments. The verb reads the extract in the folder `<extract>` (R2) and writes its data profile into `<file>` (R3). It has no setting. It reads no environment variable, asks nothing of Fineract, sends no request, connects to no database and reads no clock. It exits with `0` when the data profile was written, whatever it holds (R18); with `1` when it was refused or failed, and it then wrote no file; and with `2` when the arguments are wrong, which is any number of them but two. On standard output it writes one line `as-at` with `D`, one line `records` with the number of records of the seven files together, one line `found` with the number of `found` lines of the profile, and last one line `profile` with the SHA-256 of the file that it wrote. On standard error it writes why it stopped. This adds to MG4 R5. | MG roadmap, item MG2; MG4 R1, R2 and R5 | Tests |
| R2 | **Reading an extract.** The legacy side has one reader of an extract, and every verb that reads one uses it: `profile`; `package`, whose transform is given what it read ([MG9](mg9-transform-and-package.md) R2 and R5); and `figures`, which adds up what the legacy bank did in a parallel run ([MG8](mg8-the-parallel-run.md) R15). Before it reads a record it holds the folder to its manifest (MG4 R25): the folder has `extract.json`; the manifest is of the form `1`, has a date as `asAt`, and names the seven data files of MG4 R24 and no other; and each data file is there, with the size and the SHA-256 that the manifest gives. Then it reads each line: one JSON object, with the members of its table in MG4 and no other, each in the form that the table gives. An amount is read from its text as a decimal, and never through binary floating point (MG4 R23). One with more digits than a decimal keeps exactly is refused, and not rounded. The member `released` is `true` or `false` for a hold and `null` for any other transaction. Last it holds the records to each other: no key is empty; no two records of `customers.jsonl`, `accounts.jsonl`, `gl-accounts.jsonl` or `products.jsonl` have one key; an identifier names a customer of the extract, an account names a customer and a product of it, and a transaction names an account of it. An extract that fails any of these is refused: the verb exits with `1`, and says which file, which line by its number, and what is wrong, without the text of the line (R8). The reader checks every line before it gives a record, so a verb never works on half an extract. It writes nothing into the folder (MG4 R28). | MG4 R23 to R25 and R28; MG roadmap, closing demo, step 7, as the pattern | Tests |
| R3 | **The file of a data profile.** `<file>` must not exist, and the folder that it is to lie in must. It must not lie in a working tree of git, by the rule of MG4 R27, and not in the folder of an extract, into which nothing writes (MG4 R28), nor in that of a package (MG9 R9): the folder of a package is held to the same (MG9 R3). Otherwise the verb is refused, with `1`, before it reads the extract. On a system that has such permissions the file is made for its owner alone. The verb writes the file once it has read the whole extract and has made the whole profile, so a refusal leaves no file. A data profile holds the balance of an account beside its account number: it is kept as an extract is kept, outside the repository, and handed to no one (MG4 R28). | MG4 R27 and R28 | Tests |
| R4 | **The same extract gives the same data profile**, byte for byte. A data profile holds no time, no name of a machine or of a user, and no path. It names its extract by the SHA-256 of the manifest's bytes, which is the figure that `extract` wrote in its last line (MG4 R25). So the data profiles of two baselines of one input are the same, and the mapping can be held to one. | MG roadmap, principle 5 and closing demo, step 11; MG4 R26 | Tests; by hand |

### The data profile

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **The form.** The data profile is text in UTF-8, with no byte order mark. Each line ends with a line feed, and its fields are separated by one space. The kinds of line are those of the table below, in its order. A value or a shape, which may hold a space, is the last field of its line and goes to the end of it. A control character in one of them is written as `\u` and four hexadecimal digits, and in a key so is a space, so a line stays one line and its fields stay apart. A backslash is written so too, as `\u005c`, so what was written can be read back. Until 2027-01-03 it was written as it is. No value of either bank has one, so no profile changed, and the form keeps its number. A date is written `yyyy-MM-dd`, and an amount as the words above say. The form has the number `1`: a change to a line, to a kind of member or to a finding changes that number. | LG5 R18, as the pattern; MG roadmap, item MG2 | Tests |
| R6 | **Records and members.** The profile gives the number of records of each of the seven files, always, and then every member of every file, in the ordinal order of the file names and, within a file, in the order of the file's table in MG4. Each member has a **kind**, by the table "The kind of each member" below, and one line `member` that names the kind and says in how many records the member is empty. What follows depends on the kind. A **key**: how many different values it has, and the lowest and the highest by the ordinal order of their text. A **code**: each value that occurs, with the number of records that have it, in the ordinal order of the values. `true` and `false` are values, and so is a rate: `3.650000` is written as the extract has it. A **date**: the earliest and the latest. An **amount**: the lowest and the highest, how many are below zero, and the most decimal places that any of them has, zeros at the end aside. A **text**: the shortest and the longest length, in characters of Unicode, and each shape that occurs (R7), with the number of records that have it. A member that is empty in every record has its line `member` and no other. The kinds are fixed in code, member by member: the profile does not guess a kind from the values. | MG roadmap, item MG2: "for each field how often it is empty and what values it has" | Tests |
| R7 | **The shape of a text** is the text with each run of capital letters made one `A`, each run of small letters one `a`, and each run of digits one `9`. A letter is one that Unicode knows as a letter, in upper case or otherwise. Every other character stays as it is, a space and a hyphen too. So `David White` and `Zoë O'Neil` have the shapes `Aa Aa` and `Aa A'Aa`, `DAVID WHITE` has `A A`, `49-091-850` has `9-9-9`, and `applied for C000123` has `a a A9`. The shapes of a member say which spellings a mapping has to read, and nothing of whose they are. | MG roadmap, item MG2: "fields that are missing or are free text" | Tests |
| R8 | **No name and no tax number.** The four names of a customer and the key of an identifier are of the kind text, and no line of a data profile holds the value of a text: not a `member` line, not a finding, and not the message of a refusal. A customer is named by its customer number and an account by its account number. Neither output of the verb holds one of those values either. A balance and a figure of interest are written, beside an account number. This is why the profile can be read by more people than the extract: it still holds what an account holds, and it is kept as R3 says. | PE4 R12 and R24, as the pattern; MG4 R27 | Tests |

The lines of a data profile (R5), in their order:

| Line | Form | How many |
|---|---|---|
| `data-profile` | `data-profile 1` | One, the first. |
| `extract` | `extract <SHA-256 of the manifest's bytes>` | One. |
| `as-at` | `as-at <D>` | One. |
| `records` | `records <file> <number>` | Seven, in the ordinal order of the file names. |
| `member` | `member <file> <member> <kind> empty <number>` | One for each member of each file (R6). The lines of the next five kinds follow the `member` line that they belong to. |
| `keys` | `keys <file> <member> <different values> <lowest> <highest>` | One, for a key that is not empty everywhere. |
| `value` | `value <file> <member> <number> <value>` | One for each value of a code that occurs. |
| `dates` | `dates <file> <member> <earliest> <latest>` | One, for a date that is not empty everywhere. |
| `amounts` | `amounts <file> <member> <lowest> <highest> below-zero <number> places <number>` | One, for an amount that is not empty everywhere. |
| `lengths`, then `shape` | `lengths <file> <member> <shortest> <longest>`, and `shape <file> <member> <number> <shape>` | For a text that is not empty everywhere: one `lengths`, and one `shape` for each shape, in the ordinal order of the shapes. |
| `findings` | `findings <word> <number>` | One for each finding, always, in the order of the table of R13. Its `found` lines follow it. |
| `found` | `found <word> <key>`, and what the table of R13 names beside the key | One for each record that was found, in the ordinal order of the lines. |

The kind of each member (R6):

| File | Key | Code | Date | Amount | Text |
|---|---|---|---|---|---|
| `accounts.jsonl` | `externalId`, `client` | `product`, `currency`, `status`, `subStatus`, `nominalAnnualInterestRate`, `withHoldTax`, `allowOverdraft`, `taxGroup` | `submittedOnDate`, `approvedOnDate`, `activatedOnDate`, `closedOnDate`, `lastActiveTransactionDate`, `lastInterestCalculationDate`, `interestPostedTillDate` | `savingsAmountOnHold`, and the eight members of `summary` that are amounts | |
| `customers.jsonl` | `externalId` | `status`, `legalForm` | `activationDate`, `submittedOnDate`, `activatedOnDate`, `closedOnDate` | | `firstname`, `lastname`, `fullname`, `displayName` |
| `gl-accounts.jsonl` | `glCode` | `type`, `usage`, `disabled`, `manualEntriesAllowed` | `runningBalanceDate` | `runningBalance` | `name` |
| `identifiers.jsonl` | `client` | `documentType`, `status` | | | `documentKey` |
| `products.jsonl` | `shortName` | `currency`, `decimalPlaces`, `nominalAnnualInterestRate`, the four codes of interest, `withHoldTax`, `allowOverdraft`, `isDormancyTrackingActive`, `taxGroup`, `accountingRule`, and `accountingMappings`, of which each pair is one value, written `<name>=<glCode>` | | | `name` |
| `taxes.jsonl` | | `group`, `component`, `percentage`, `creditAccount` | `startDate` | | |
| `transactions.jsonl` | `account`, `externalId` | `transactionType`, `entryType`, `reversed`, `released` | `date`, `submittedOnDate` | `amount`, `runningBalance` | |

### The bank's numbers, as the legacy side reads them

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **Code of its own.** A finding, and after it a cleansing rule, has to know whether a text is a customer number, an account number or a tax number of the bank. `Migration.Extract` references no core project (MG4 R2), so it cannot ask `Core.Accounts` or the tax rule. It has three small types of its own, each domain code that reads a text and nothing else, each held by its tests to the examples of the spec that owns the form. They share no code with the core projects, and none with the legacy tooling, which has a third copy for the bank that it builds (ADR 0001 point 48). The legacy side is not the judge. The new core reads every number again when a load brings it: a customer number by its type (CL2 R6), an account number by its account number rule (CL2 R9 and R10), and a tax number by the tax rule (PE4 R13). A number that the legacy side read and the new core does not read stops the load, and is a defect of one of the two (MG5). The types are deleted with the legacy side after cutover (ADR 0001 point 12). | ADR 0001 points 5, 9, 12 and 48; MG4 R2; MG roadmap, principle 3 | Architecture test (SK1 R7); tests |
| R10 | **A customer number** is the letter `C` and six digits, matched exactly (CL2 R6). The new core issues those from `C100001` up. So a customer number of a legacy bank is **free of the core's** when it is `C100000` or below. | CL2 R6; LG3 R5 | Tests |
| R11 | **An account number** is read as New Zealand's rule reads it (CL2 R10): nineteen characters `BB-bbbb-AAAAAAA-SSS`, the bank number `99`, the branch number `0001`, a base below `0990000`, and a sum of the sixteen digits, each times its weight, that divides by 11. The weights are those of CL2 R10. Its **serial** is the first six digits of its base. The new core issues the serials from `050000` up. So an account number of a legacy bank is free of the core's when its serial is below `050000`. `99-0001-0000037-000` is read, and has the serial `000003`. `99-0001-0000038-000`, `98-0001-0000037-000` and `99-0001-0000037-00` are not read. `99-0001-0500007-000` is read, and is not free. | CL2 R9 and R10; LG2 R20 to R23 | Tests |
| R12 | **A tax number**, and what a text is when it is none. The type reads a text of eight or nine digits by the five steps of PE4 R9, and gives the number as its digits with no zero before them. Of any text it says one of four things. **Read**: the text is a tax number as it stands. **Spelled**: it is none as it stands, and is one when every hyphen is taken out of it. **Fails**: with every hyphen taken out it is eight or nine digits, and is no tax number. **Text**: anything else. `49091850`, `35901981`, `49098576` and `136410132` are read. `49-091-850` and `136-410-132` are spelled. `136410133` and `136-410-133` fail. `9125568`, `49 091 850` and `applied for C000123` are text. The type knows the name of the one identifier type that holds a tax number in the legacy bank, `IRD number` (MG6 R6). | PE4 R9; MG6 R6, R7 and R19 | Tests |

### Findings

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R13 | **A finding** is one thing that the profile looks for in every record of a kind, or in a group of records. It has a word. The profile has the twenty-five findings of the table below, and writes for each one line `findings`, with the number of records that were found, also when that is zero, and one line `found` for each. A record may be found by several findings. A finding looks at what the extract holds and at nothing else: the profile is not given the dirty data list of the legacy tooling (MG6 R31), and no word of a finding says how a record came to be as it is. | MG roadmap, item MG2: "the findings that a mapping has to know"; MG6 R31 | Tests |
| R14 | **Customers, and their tax numbers.** A customer's tax number is the `documentKey` of its identifier of the type `IRD number`. A customer with none is found under `no-tax-number`. Where a customer has more than one, each is looked at, and the customer has one line in a finding, or one for each group that it stands in. One whose key is spelled, fails or is text, by R12, is found under the finding of that word. Two customers have **the same tax number** when their keys are read or spelled, and give the same number. Two customers have **the same name** when their `displayName` is the same once both are made upper case, by the rule of no language. Each of these two findings makes groups. A group's customers are found but for the one with the lowest customer number, and each line names that lowest number. The first is strong evidence that two customers are one person, and the second is weak: the legacy bank draws its names from short lists, and two people may have one name (LG3 R7). The profile says which evidence it has, and holds nobody to be one person. A customer has **no account in use** when none of its accounts is active. | MG roadmap, item MG2 and section 7, rows 17 and 20; MG6 R18 and R19; LG3 R7; PE7 R8 | Tests |
| R15 | **Accounts.** An account's rate is **not its product's** when its `nominalAnnualInterestRate` and that of its product differ as decimals (LG6 R74). An account is in **a state that the mapping does not know** when it is neither active nor closed. It is **blocked** when its `subStatus` is not `SavingsAccountSubStatusEnum.none`, whatever the sub-status is. A closed account is found when it holds a balance that is not zero, and when it shows a figure of interest that is not zero: the first is money that nobody can take out, and the second is interest that was earned and never posted (LG6 R23 and R79). In every finding a figure that is `null` counts as zero. | MG roadmap, item MG2: "an account in a state that the new core does not have"; LG6 R23, R72, R74, R79 and R80 | Tests |
| R16 | **Money.** **What an account's transactions give** is a sum over its records of `transactions.jsonl` that move money: those whose `reversed` is `false` and whose type is neither `onHold` nor `release`, named without the beginning `savingsAccountTransactionType.`. It is the `amount` of each whose `entryType` is `CREDIT`, less that of each whose `entryType` is `DEBIT`. In the legacy bank the first are deposits and interest postings, and the second withdrawals and tax. A transaction that moves money and has another `entryType`, or none, counts as nothing here, and the `value` lines of `entryType` show that there is one. This is the sum of the control report's check `movements`, for one account (LG5 R10 and R16), and it is what Fineract itself makes of a balance (LG6 R83). An account is found when its `accountBalance` is below zero; when it has more decimal places than its product's `decimalPlaces`, zeros at the end aside; and when it is not what the account's transactions give. An account is found when its `savingsAmountOnHold`, with `null` as zero, is not the sum of the amounts of its holds in place. A GL account that a product names as its `savingsControlAccount` is found when its `runningBalance`, with `null` as zero, is not the sum of the `accountBalance` of every account of the products that name it, in any state. The profile makes these sums to compare two files of one extract. None of them is a control total, and none goes into a package (MG roadmap, principle 1; MG4 R29). | MG roadmap, item MG2: "a balance that the transactions do not add up to"; MG4 R18 and R19; MG6 R25 and R36; LG5 R16 | Tests |
| R17 | **Time.** An active account is **unused for a year** when its `lastActiveTransactionDate` is 365 days or more before the open date. The profile reads no product of the new core: 365 days is the dormancy period that the products of a local bank set (PE5 R23), written once in the legacy side, and the finding says which accounts a first close would make dormant under it. An account's last active transaction date is **not what its transactions give** when it is not the latest `date` among its deposits and withdrawals whose `reversed` is `false`, or its `activatedOnDate` when it has none (LG6 R76). One of the two dates that is not there is written `none`, and two that are not there are the same. An account has **back-dated** business when a deposit or a withdrawal of it has a `submittedOnDate` after its `date`, and **undone** business when one has `reversed` `true`. For these two the line gives the number of such transactions. An interest posting that Fineract made anew is neither (LG6 R35). | MG roadmap, item MG2 and section 7, row 21; ADR 0010 point 35; LG6 R11, R35 and R76; PE5 R23 | Tests |
| R18 | **The profile decides nothing.** It leaves no record out and changes none. It knows no cleansing rule and no row of the mapping: it knows the three forms of R10 to R12, the name of one identifier type, which transactions move money (R16), and the 365 days of R17. It is written, and the verb exits with `0`, whatever the findings are: a bank with every kind of dirty data is profiled like a clean one. What becomes of a record that was found is said by the mapping spec and its cleansing rules, and carried out by the transform. | MG roadmap, items MG2 and MG9, and principle 6 | Tests |

The findings (R13), in the order of the data profile:

| Word | A record is found when | Its key | Beside its key |
|---|---|---|---|
| `customer-number-unread` | A customer's `externalId` is no customer number (R10). | The `externalId`. | |
| `customer-number-issued` | A customer number is not free of the core's (R10). | The customer number. | |
| `same-tax-number` | A customer has the same tax number as one with a lower customer number (R14). | The customer number. | The lowest customer number of its group. |
| `same-name` | A customer has the same name as one with a lower customer number (R14). | The customer number. | The lowest customer number of its group. |
| `no-tax-number` | A customer has no identifier of the type `IRD number`. | The customer number. | |
| `tax-number-spelled` | A customer's tax number is spelled (R12). | The customer number. | |
| `tax-number-fails` | It fails. | The customer number. | |
| `tax-number-text` | It is text. | The customer number. | |
| `no-account-in-use` | A customer has no active account. | The customer number. | |
| `account-number-unread` | An account's `externalId` is no account number (R11). | The `externalId`. | |
| `account-number-issued` | An account number is not free of the core's (R11). | The account number. | |
| `rate-not-products` | An account's rate is not its product's (R15). | The account number. | Its rate, and its product's, each as an amount. |
| `state-unknown` | An account is neither active nor closed. | The account number. | Its `status`, without the beginning `savingsAccountStatusType.`. |
| `blocked` | An account is blocked. | The account number. | Its `subStatus`, without the beginning `SavingsAccountSubStatusEnum.`. |
| `closed-with-balance` | An account is closed, and its `accountBalance` is not zero. | The account number. | The balance. |
| `closed-with-interest` | An account is closed, and its `interestNotPosted` is not zero. | The account number. | The figure. |
| `balance-below-zero` | An account's `accountBalance` is below zero. | The account number. | The balance. |
| `balance-fraction` | It has more decimal places than its currency. | The account number. | The balance. |
| `balance-not-transactions` | It is not what the account's transactions give (R16). | The account number. | The balance, and what the transactions give. |
| `on-hold-not-holds` | An account's amount on hold is not the sum of its holds in place. | The account number. | The amount on hold, and the sum. |
| `accounts-not-gl` | The accounts under a GL account do not add up to it (R16). | The `glCode`. | The sum of the balances, and the running balance. |
| `unused-a-year` | An active account is unused for a year (R17). | The account number. | Its `lastActiveTransactionDate`. |
| `last-use-not-transactions` | An account's last active transaction date is not what its transactions give. | The account number. | The date that it has, and the date that they give. |
| `back-dated` | An account has back-dated business. | The account number. | The number of such transactions. |
| `undone` | An account has undone business. | The account number. | The number of such transactions. |

Lines of the data profile of the migration bank, as R5 to R17 give them from what was seen ("What was found in the two banks"). Lines that are left out are marked `…`.

```
data-profile 1
extract 49481a9f93ef8d3d7cdac3e25697438a90607104d91f8660529f9f17e7e1ff08
as-at 2026-12-05
records accounts.jsonl 473
…
member accounts.jsonl status code empty 0
value accounts.jsonl status 425 savingsAccountStatusType.active
value accounts.jsonl status 46 savingsAccountStatusType.closed
value accounts.jsonl status 2 savingsAccountStatusType.submitted.and.pending.approval
…
member accounts.jsonl nominalAnnualInterestRate code empty 0
value accounts.jsonl nominalAnnualInterestRate 6 0.000000
value accounts.jsonl nominalAnnualInterestRate 82 1.825000
value accounts.jsonl nominalAnnualInterestRate 337 3.650000
value accounts.jsonl nominalAnnualInterestRate 48 4.380000
…
member accounts.jsonl accountBalance amount empty 0
amounts accounts.jsonl accountBalance -344.54 805761.83 below-zero 2 places 3
…
member customers.jsonl displayName text empty 0
lengths customers.jsonl displayName 8 24
shape customers.jsonl displayName 5 A A
shape customers.jsonl displayName 380 Aa Aa
shape customers.jsonl displayName 3 Aa Aa 9 Aa
…
member identifiers.jsonl documentKey text empty 0
lengths identifiers.jsonl documentKey 8 19
shape identifiers.jsonl documentKey 319 9
shape identifiers.jsonl documentKey 27 9-9-9
shape identifiers.jsonl documentKey 14 a a A9
…
findings same-tax-number 2
found same-tax-number C000330 C000128
found same-tax-number C000358 C000228
…
findings balance-below-zero 2
found balance-below-zero 99-0001-0000424-000 -344.54
found balance-below-zero 99-0001-0002649-000 -224.14
…
findings accounts-not-gl 2
found accounts-not-gl 2010-NZD 3942377.215 3960477.93
found accounts-not-gl 2010-USD 2050182.055 2050182.05
```

### What the mapping was written from

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R19 | **What was found is written here, and held.** The section "What was found in the two banks" says what a data profile holds of the baseline of the migration bank and of that of the default bank. It was seen on 2026-12-31, before the verb exists, by reading the files of one extract of each baseline by hand. The mapping and the cleansing rules below were written from it. When the verb is built, its data profile of an extract of each baseline is set against that section, figure for figure. Where one differs, either the verb or the section is wrong: the section, and every rule of this spec that was written from the figure, is corrected in the same change, and the user is told. The same bank gives the same extract and the same profile (MG4 R26; R4), so the figures hold until the legacy tooling changes what it builds. | MG roadmap, item MG2: "written into the spec as it was seen, with the date"; LG6 R8, as the pattern | By hand |

### The mapping spec

The package is in the bank's words, and its files are MG9's. Where a table below says "the package says", it says what a package has to be able to say of a customer or an account. The names of the members of a package's files are MG9's to give, and what the new core keeps of each is MG3's.

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R20 | **What the mapping spec is.** It is the rules R20 to R38 of this spec, with the tables under them. For each member of `customers.jsonl` and of `accounts.jsonl` a table says what becomes of it. Of the other files the rules and the tables name each member that the mapping reads, and a member that they do not name is not brought. It is written for the legacy bank as the legacy tooling builds it, from what the data profile found (R19), and it holds for every such bank, the default bank and the migration bank among them. The transform carries it out, and nothing else does (MG9). It has a row for what was seen, and none for what was not: where a member holds a value that no row covers, the transform does not guess, and stops (R37). A bank that holds such a value gets its row first, by a change to this spec. The mapping names nothing of the new core but what its glossary names, and it is the last document of a migration that names anything of Fineract's. | MG roadmap, item MG2, and principles 3 and 6; ADR 0010 points 9 and 47 | Review; the transform's tests (MG9) |
| R21 | **What is brought.** An account is brought when it is active, and the new core takes it on as `open`: the legacy bank has no dormant state (LG2 R8). An account in any other state is left out, by a cleansing rule that names it (`CR1` to `CR4`), or stops the transform. A customer is brought when at least one of its accounts is brought, and is otherwise left out by `CR8`. So every record of `customers.jsonl` and of `accounts.jsonl` is either brought or named by a rule that leaves it out: no record is missing that no rule names. An identifier becomes tax data, or is named by a rule (R23). A transaction is not brought: a migration brings balances, and no history (ADR 0010 point 2). The mapping reads the transactions for two things, the holds in place (R27) and what an account's transactions give (R26), and for nothing else: the date since which an account is unused is on the account (R29). The balance of a GL account is brought (R30). A product and a tax component are not brought: they are reference data (R31). | ADR 0010 points 2, 3 and 11; MG roadmap, closing demo, step 6, and section 7, rows 17 and 18 | Review; the transform's tests (MG9) |
| R22 | **A customer.** The package says three things of a customer: its customer number, its customer kind and its name (CL2 R5). The number is the `externalId`, unchanged: a customer keeps its number (CL2 R6; ADR 0010 point 26). The kind is `organisation` for the `legalForm` `legalFormType.entity`, and `person` for `legalFormType.person`. The name is the `displayName`, as it is: one text, with no space taken off and no letter changed, so a name that the legacy bank holds in capital letters stays in capital letters. It is 1 to 140 characters with no control character among them, or the transform stops. Nothing else of a customer is brought: not the day on which it became a customer, which no rule of the new core would read. The table "A customer" below has every member. | MG roadmap, section 7, row 17; CL2 R5 and R6; ADR 0010 point 26; LG3 R6 and R7 | Review; the transform's tests (MG9) |
| R23 | **Tax data.** The package says, for a customer that is brought and whose tax number is read or spelled (R12): the tax number, as the digits that R12 gives; a chosen rate, or none; and that the customer is not exempt. The load sets it from the business date of the load (PE4 R13; ADR 0010 point 34). A spelled number is named by `CR9`. **The chosen rate of a person** is the rate at which the legacy bank withheld from that customer: the `percentage` of the one tax component of the tax group that the customer's accounts name, by the table below. For every person of both banks that is 17.5, which a person may choose under RWT (PE4 R10). **An organisation has no chosen rate**: the legacy bank withheld nothing from one, and the tax rule gives an organisation with a tax number 28%. **The legacy bank withholds by the account, and the new core by the customer.** Two kinds of customer would be taxed by the new core where the legacy bank took nothing, or at another rate, and no cleansing rule would say so: a person from some of whose accounts that are taken on the legacy bank withheld and from others not, whether or not there is tax data to bring, and an organisation with an account that is taken on from which it withheld. Each stops the transform. Neither bank has one. A customer whose tax number fails or is text, and one that has none, gets no tax data, and is named by `CR10`: the new core then has nothing of that customer, and the tax rule says what that means, which under RWT is 45% (PE4 R10). The text that the legacy bank held is not brought: the new core has no place for a tax number that is none. A migration makes up no tax number and no exemption. | MG roadmap, section 7, row 20; ADR 0010 points 32 to 34; PE4 R9, R10, R12 and R13; MG6 R6 to R8 and R19; LG2 R6 | Review; the transform's tests (MG9) |
| R24 | **An account.** The package says of an account that is taken on: its account number, its customer, its product (R25), the day on which the legacy bank opened it, its balance (R26), its holds and its account freeze (R27), its opening accrued interest (R28), and the date since which it is unused (R29). The account number is the `externalId`, unchanged (CL2 R10). The customer is `client`. The day on which the legacy bank opened it is `activatedOnDate`: the new core keeps it beside the account, and reads nothing from it (ADR 0010 point 26). The account's opening date is the business date of the load (ADR 0010 point 25), and the mapping gives none. The account's currency is its product's, in the legacy bank and in the new core, and an account whose `currency` is not its product's stops the transform. The table "An account" below has every member. | MG roadmap, section 7, row 18; ADR 0010 points 25 and 26; CL2 R10 and R11 | Review; the transform's tests (MG9) |
| R25 | **The product of an account.** In the legacy bank a rate is the account's own: it is the product's rate on the day the account was opened, and it stays (LG6 R74). In the new core a rate is the product's, and every account of a product has it (PE1 R16; glossary, "Rate set"). So the mapping gives an account the product that pays the rate that the account has. **An account whose rate is its product's** is taken on under the product whose code is the `shortName`, by the first table below. **An account whose rate is not its product's** is taken on under the product that the second table names for its short name and its rate, and is named by `CR5`. A short name, or a pair of a short name and a rate, that has no row stops the transform. The two corporate products are in the first table: their accounts are taken on under `CNZD` and `CUSD`, whatever the new core pays under those (MG roadmap, section 7, row 29). The other parameters of a legacy product are read only to see that the bank is the bank that this mapping was written for: a product that an account is taken on from has the decimal places of its currency, cash accounting, no overdraft, no tracking of dormancy, and interest on the daily balance, by 365 days in a year, compounded and posted monthly (LG2 R8 and R9). For a product of which the mapping asks a rate (R32), that rate is one that the new core can hold: from 0 to 100, with at most four decimal places (PE1 R9). One that has another value stops the transform. What the new core's products have to be is R32. | MG roadmap, section 7, rows 16 and 29; LG6 R74; LG2 R7 to R9; PE1 R6, R16 and R25; MG6 R10 | Review; the transform's tests (MG9) |
| R26 | **The balance.** The package says the balance of an account as money: an amount at or above zero, in whole minor units of the account's currency. It is the `accountBalance`, exactly as the extract has it (ADR 0004 point 16), when that is such an amount and is what the account's transactions give (R16). When it is not what the transactions give, `CR7` decides. An account whose transactions do not give such an amount stops the transform, whatever balance it shows: no account is brought with a balance below zero, and none with a fraction of a minor unit (ADR 0010 point 21; ADR 0004 point 17). An account with a balance of zero is taken on, and has no opening posting (ADR 0010 point 21). The `availableBalance` is not brought: the new core works it out from the balance and the holds (CL5 R5). | ADR 0004 points 16 and 17; ADR 0010 points 18, 21 and 24; MG6 R25; LG6 R82 and R83 | Review; the transform's tests (MG9) |
| R27 | **Holds, and blocks.** Each hold in place of an account that is taken on becomes one hold of the new core (CL5 R10): its money is the `amount`, and its stated reason is `Taken on: hold of <date>, reference <externalId>`, or without the reference when the transaction has none or when the text would be longer than 140 characters. A reference that holds a control character stops the transform: the new core takes no such stated reason. A hold that was released is history, and is not brought (ADR 0010 point 3). The amounts of an account's holds in place add up to its `savingsAmountOnHold`, and to no more than its balance as the package says it, or the transform stops. So the available balance of an account is after the migration what it was before, but for an account whose balance `CR7` changed: its holds are the same, and its balance is not. A **block** becomes an account freeze (CL5 R13), by the table below. A block on debits and a block on all activity each have a freeze of the same kind. A block on credits alone has none: the new core has no freeze that blocks credits only. It becomes a freeze on all activity, and is named by `CR6`: nothing that the legacy bank refused is taken by the new core before an operator has looked at the account. The extract does not hold why an account was blocked, so the stated reason of the freeze is a text of the mapping's. An account that is frozen is taken on with its balance, its holds and its interest like any other. | MG roadmap, section 7, row 18; CL5 R5, R10 and R13; MG4 R19; MG6 R14; LG6 R72 and R77 | Review; the transform's tests (MG9) |
| R28 | **The opening accrued interest** of an account that is taken on is its `interestNotPosted`, exactly as the extract has it, as at `D` (ADR 0010 points 27 and 31). The transform works out no interest. The figure is at or above zero. It has the decimal places of the product (LG6 R21), and an unrounded amount holds as many and more. A figure with more than eight decimal places, or with more than 15 digits before the point, would be refused by a load (MG5 R7), and stops the transform. The package says a figure for every account that is taken on, zero where Fineract shows zero. Whether the account then gets a record of it depends on whether its product of the new core pays interest, which the load knows and the transform does not (ADR 0010 point 27). The extract was refused unless every active account's figure was as at `D` (MG4 R14). The transform does not rely on that: an active account whose `lastInterestCalculationDate` is neither `D` nor empty beside a figure of zero stops it. | ADR 0010 points 27 to 31; MG4 R14; LG6 R21 and R84 | Review; the transform's tests (MG9) |
| R29 | **The date since which an account is unused** is its `lastActiveTransactionDate`, as the extract has it. This is how the day of ADR 0010 point 35 is read from the legacy bank's records: Fineract keeps it as the date of the account's latest deposit or withdrawal that is not undone, or the date on which the account was activated when it has none, and an interest posting, a tax and a hold do not move it (LG6 R76). That is the new core's rule of a use (PE5 R5), with one difference: it is the date that a transaction carries, and not the day on which it was booked. For a back-dated transaction the first is earlier, and the mapping takes it: it is the day on which the customer's money moved. The date is not after `D`. It may lie before the first business date of the new core. It is a column of the account's, and the transactions say the same by another path: their latest deposit or withdrawal that is not undone, or the activation. Where the two differ, which is the finding `last-use-not-transactions` (R17), no rule says which one is right, and the transform stops. The mapping makes no account dormant: an account whose date lies a dormancy period back is due on the business date of the load, and the first close makes it dormant (ADR 0010 point 38). | ADR 0010 points 35 to 38; MG roadmap, section 7, row 21; LG6 R76; PE5 R5 and R6; MG6 R12 | Review; the transform's tests (MG9) |
| R30 | **The GL.** The package says the balance of a GL account of the new core for each GL account of the legacy bank that has a `runningBalance` other than zero, by the table "The GL accounts" below: the GL account number, its type, its currency and the amount, on the side that raises an account of that type (ADR 0010 points 18 and 22). A GL account that accounts stand under, which is the `savingsControlAccount` of a product, gets none: its balance comes by the opening postings of its accounts (ADR 0010 point 22). A `glCode` that holds a balance and has no row stops the transform, and so does one whose `type` is not that of its row. The legacy bank's trial balance comes whole: income and expense too. The interest payable of the new core has no row: the legacy bank's accounting is cash based, and the opening accrued interest fills it (ADR 0010 points 29 and 30). | ADR 0010 points 17 to 23, 29 and 30; MG4 R20; LG2 R3, R4 and R9 | Review; the transform's tests (MG9) |
| R31 | **Reference data is not migrated.** The ledger currencies, the chart and the products of the new core are the bank's own choice. An operator makes them before the load, by the requests that make a local bank's (CL3 R8; PE1 R7), and a package brings none of them. The mapping names a product by its product code and a GL account by its GL account number, and R32 says what each has to be. A load reads the reference data first and refuses a package that names what the core lacks, with one line for each lack ([MG5](mg5-load-and-the-migration-reconciliation.md) R14). Nothing of a product changes after it is opened but its rates, and a loaded core is not reset, so the load is the last moment at which a wrong product costs nothing. `products.jsonl` and `taxes.jsonl` are read for R23 and R25, and are part of the archive. | MG roadmap, section 7, row 16; PE1 R6; ADR 0002 point 37 | Review |
| R32 | **The reference data of a core that is loaded.** Before a package of the legacy bank is loaded, the new core holds what the table "The reference data" below lists: two ledger currencies, seven GL accounts for each of them, and the products that the package names. The first business date of the core is the business date of the load (ADR 0010 point 14), and an operator sets it before this reference data is made ([MG5](mg5-load-and-the-migration-reconciliation.md) R14). A product that accounts are taken on under pays the rate that those accounts had: `SNZD` the rate of the legacy product on `D`, which is 4.38 for the migration bank and 3.65 for the default bank, and `SNZD-OLD` 3.65. `SNZD-OLD` is needed only by a bank in which `CR5` named an account. The two corporate products are the local bank's (PE4 R31), as row 29 decides. This is what PE1 R25 and CL3 R29 left to MG. [MG3](mg3-the-load-path-in-the-new-core.md) R36 gives the migration transit account its number, `1090-<CUR>`, and its type. A mock run makes all of this by itself, by the requests of an operator: `POST /operator/core/first-business-date`, `ledger-currencies`, `gl-accounts` and `products`, with the products that the package names, each at the rate of its line ([MG7](mg7-the-mock-run-by-one-command.md) R11 and R12). A product that this table gets needs a row in the script too. | MG roadmap, section 7, rows 16 and 29; PE1 R25; CL3 R29; PE2 R39; PE4 R31; PE5 R23 | Review; by hand (MG7) |
| R33 | **The serials.** The new core issues customer numbers from `C100001` and account numbers from the serial `050000` (CL2 R6 and R10). The legacy bank has left both free. In the migration bank the highest customer number is `C000388`, and the highest serial of an account number is `000425`, in `99-0001-0004257-000`. In the default bank they are `C000137` and `000149`. So a customer and an account keep their numbers, and the number of a customer or an account that is left out is never issued to another. The data profile confirms it for each extract, by the two findings `customer-number-issued` and `account-number-issued`, and a number that is not free stops the transform (R37). This is what CL2 R6 and R10 left to MG2. | "Left to MG2"; CL2 R6 and R10; MG6 R2 | By hand; the transform's tests (MG9) |
| R34 | **What the mapping asks of the new core, of a package and of a load.** Of the new core (MG3): to take on a customer with a number that it does not issue, a kind and a name; to take on an account with a number that its rule reads and does not issue, under a product, with the day on which it was first opened, a balance at or above zero, an opening accrued interest at or above zero, a date since which it is unused that may lie before the first business date, any number of holds, each with its money and a stated reason, and at most one account freeze, of either kind, with a stated reason; to take on an account that is frozen for all activity with everything that it brings; and an opening posting for a GL account. It asks nothing new for tax data: the use case of PE4 R13 sets it. It asks for no state but `open`, for no freeze on credits alone, and for nothing of a customer's past. Of a package (MG9): to say what R22 to R30 say, and what each cleansing rule did (R35). It also names each product that an account is taken on under, with the currency and the rate that the mapping asks of that product, and with no rate for the corporate ones, so that a load can hold the core's reference data to it (MG9 R8). Of a load (MG5): to set the tax data from its business date; and to hold the core's reference data to the package, at least in what cannot be put right afterwards, which is the currency of a product and the type and the currency of a GL account. A load also holds a product's rate to the rate that its accounts had: the rate set that holds on the business date has one tier, from zero, at the rate of the package ([MG5](mg5-load-and-the-migration-reconciliation.md) R14). What the first sentence asks of the new core, [MG3](mg3-the-load-path-in-the-new-core.md) has built: R13 takes customers on, R24 accounts, and R9 makes the opening posting of a GL account. | MG roadmap, items MG3, MG5 and MG9, and section 7, row 4; ADR 0010 point 47 | Review |

A customer (R22). "From" names the member of `customers.jsonl`.

| The package says | From | How |
|---|---|---|
| The customer number | `externalId` | Unchanged. It is a customer number that is free of the core's (R10), or the transform stops. |
| The customer kind | `legalForm` | `legalFormType.person` is `person`, and `legalFormType.entity` is `organisation`. |
| The name | `displayName` | Unchanged. |
| Nothing | `firstname`, `lastname`, `fullname` | Not brought: the `displayName` holds them. |
| Nothing | `status` | Not brought. A customer that is brought has `clientStatusType.active`, or the transform stops. |
| Nothing | `activationDate`, `submittedOnDate`, `activatedOnDate`, `closedOnDate` | Not brought. A customer that is brought has no `closedOnDate`, or the transform stops. |

Tax data (R23). "From" names the member of `identifiers.jsonl`, or says where else the value is read.

| The package says | From | How |
|---|---|---|
| Whose tax data it is | `client` | The customer number. |
| The tax number | `documentKey`, of the identifier whose `documentType` is `IRD number` | Read: unchanged. Spelled: without its hyphens (`CR9`). Fails or text: no tax data (`CR10`). An identifier of another type, or one whose `status` is not `clientIdentifierStatusType.active`, stops the transform. |
| The chosen rate | For a person: `percentage` in `taxes.jsonl`, of the one component of the `taxGroup` of the customer's accounts that are taken on | `17.500000` is 17.5. Any other percentage, two accounts with two percentages, a person none of whose accounts withholds, and one of whose accounts some withhold and others do not, stop the transform. For an organisation: none, and an account that withholds stops the transform. |
| That the customer is not exempt | Nothing | The legacy bank holds no exemption. |

An account (R24). "From" names the member of `accounts.jsonl`.

| The package says | From | How |
|---|---|---|
| The account number | `externalId` | Unchanged. It is an account number that is free of the core's (R11), or the transform stops. |
| The customer | `client` | The customer number. |
| The product code | `product`, `nominalAnnualInterestRate` | By R25. |
| The day on which it was first opened | `activatedOnDate` | Unchanged. It is not after `D`. |
| The balance | `accountBalance` | By R26. |
| The opening accrued interest | `interestNotPosted` | Unchanged (R28). |
| The date since which it is unused | `lastActiveTransactionDate` | Unchanged (R29). It is what the transactions give, or the transform stops. |
| The account freeze | `subStatus` | By R27. |
| The holds | `transactions.jsonl` | By R27. |
| The currency | `currency` | Unchanged, for whoever reads the package (MG9 R13). The new core takes it from the product. It is the product's, or the transform stops. |
| Nothing | `status` | Says whether the account is brought (R21). |
| Nothing | `submittedOnDate`, `approvedOnDate`, `closedOnDate` | Not brought. |
| Nothing | `withHoldTax`, `taxGroup` | Not brought: in the new core the tax rule decides by the customer (PE4 R18). Read for the chosen rate, and for whether the legacy bank withheld as the new core will (R23). |
| Nothing | `allowOverdraft` | Not brought. It is `false`, or the transform stops. |
| Nothing | `savingsAmountOnHold` | Not brought: the holds give it. Read for R27. |
| Nothing | `availableBalance`, `totalDeposits`, `totalWithdrawals`, `totalInterestEarned`, `totalInterestPosted`, `totalWithholdTax`, `interestPostedTillDate` | Not brought: history, or worked out in the new core. |
| Nothing | `lastInterestCalculationDate` | Not brought. Read for R28. |

The product of an account whose rate is its product's (R25):

| `shortName` | Product code |
|---|---|
| `SNZD` | `SNZD` |
| `SUSD` | `SUSD` |
| `CNZD` | `CNZD` |
| `CUSD` | `CUSD` |

The product of an account whose rate is not its product's (R25, `CR5`). Rates are compared as decimals.

| `shortName` | The account's rate | Product code |
|---|---|---|
| `SNZD` | 3.65 | `SNZD-OLD` |

Blocks (R27):

| `subStatus` | Account freeze | Stated reason |
|---|---|---|
| `SavingsAccountSubStatusEnum.none` | None. | |
| `SavingsAccountSubStatusEnum.blockDebit` | `debits` | `Taken on with a block on debits` |
| `SavingsAccountSubStatusEnum.block` | `allActivity` | `Taken on with a block on all activity` |
| `SavingsAccountSubStatusEnum.blockCredit` | `allActivity` (`CR6`) | `Taken on with a block on credits, kept as a block on all activity` |
| Any other | | The transform stops. |

The GL accounts (R30). `<CUR>` is `NZD` or `USD`, so each row is two rows.

| `glCode` | Type | GL account of the new core | How its balance comes |
|---|---|---|---|
| `1010-<CUR>` | `accountType.asset` | `1010-<CUR>`, an asset | The `runningBalance`, by an opening posting. |
| `2010-<CUR>` | `accountType.liability` | `2010-<CUR>`, a liability with a subledger | By the opening postings of the accounts that are taken on. None of its own. What the closed accounts hold goes to `2040-<CUR>` (`CR3`). |
| `2030-<CUR>` | `accountType.liability` | `2030-<CUR>`, a liability | The `runningBalance`, by an opening posting. It is the tax that the legacy bank withheld and has not paid over (ADR 0010 point 32). |
| `5010-<CUR>` | `accountType.expense` | `5010-<CUR>`, an expense | The `runningBalance`, by an opening posting. |
| `1900-<CUR>`, `2900-<CUR>`, `4900-<CUR>`, `5900-<CUR>` | | None. | They hold no entry (LG2 R3). One that holds a balance stops the transform. |
| None | | `2020-<CUR>`, a liability | Not from the legacy bank's GL. The load books the opening accrued interest to it, against `5010-<CUR>` (ADR 0010 point 29). |
| None | | `2040-<CUR>`, a liability | What `CR3` left out, as one amount for each currency, by an opening posting. |

The reference data (R32):

| What | Of the new core |
|---|---|
| Ledger currencies | `NZD` and `USD`. |
| GL accounts, for each currency | `1010-<CUR>`, `Settlement (<CUR>)`, an asset. `2010-<CUR>`, `Customer deposits (<CUR>)`, a liability with a subledger. `2020-<CUR>`, `Interest payable (<CUR>)`, a liability. `2030-<CUR>`, `Withholding tax payable (<CUR>)`, a liability. `2040-<CUR>`, `Balances of closed accounts (<CUR>)`, a liability. `5010-<CUR>`, `Interest expense (<CUR>)`, an expense. And the migration transit account of the currency, `1090-<CUR>`, `Migration transit (<CUR>)`, an asset with no subledger ([MG3](mg3-the-load-path-in-the-new-core.md) R36). The first four and the sixth are the local bank's (CL3 R29). |
| `SNZD` | `Savings account (NZD)`. Under `2010-NZD`. It pays interest, by `actual365`, with one tier from zero at the rate of the legacy product on `D`. Its GL accounts are `5010-NZD`, `2020-NZD` and `2030-NZD`. Its dormancy period is 365. |
| `SNZD-OLD` | `Savings account (NZD), earlier rate`. As `SNZD`, at 3.65. No account is opened under it after the migration: nothing in the core keeps that, and the bank does. |
| `SUSD` | `Savings account (USD)`. Under `2010-USD`. As `SNZD`, with the GL accounts of USD, at the rate of the legacy product, which is 1.825. |
| `CNZD`, `CUSD` | `Corporate account (<CUR>)`. Under `2010-<CUR>`. As the local bank has them (PE4 R31; PE5 R23): they pay 1.825% and 0.73%, with the GL accounts of their currency, and set no dormancy period. This is row 29, as the user decided it. |
| The tax rule | `nzRwt`, which a core is composed with (PE4 R8 and R9). |

### The cleansing rules

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R35 | **A cleansing rule** says what the transform does with one kind of record that cannot be brought as it is. It has an id, `CR` and a number, which never changes and is never reused. It says which records it holds for, what it does, what it counts, and what it names of each record. The transform has the eleven rules of the table below, and no other way to leave a record out or to change a value. For each rule a package says how many records it held for, and names each, by its customer number or its account number, with what the table lists beside it. Where a rule moves money, it gives the amounts too, and their sum for each currency. A record may be named by more than one rule. A rule that holds for no record is in the report with the number zero. The report holds no name of a customer and no tax number. It is the file `cleansing.txt` of a package, text in a fixed form with one line for each rule, one for each record and one for each sum ([MG9](mg9-transform-and-package.md) R15 and R16). The rules that decide which accounts are brought, `CR1` to `CR4`, are applied first, then `CR5` to `CR7` to the accounts that are taken on, then `CR8`, and then `CR9` to `CR11` to the customers that are brought. | MG roadmap, principle 6, item MG2, and closing demo, step 6; ADR 0004 point 17 | Review; the transform's tests (MG9) |
| R36 | **The eleven rules** are those of the table "The cleansing rules" below. Two of them have work in a bank with no dirty data, `CR1` and `CR8`, because the generator closes the accounts that it calls unused (LG3 R8), and a customer may be left with none. The roadmap said that on the clean baseline no cleansing rule has anything to do (its section 7, row 4). That holds for the other nine. | MG roadmap, section 7, rows 4 and 16 to 20; LG3 R8 | Review; the transform's tests (MG9) |
| R37 | **What stops the transform.** A record that no row of the mapping and no cleansing rule covers is not repaired and not left out. The transform stops, writes no package, and lists every such record by its key, with the member and what was wrong with it, and never a name or a tax number (MG roadmap, principle 6). It goes through every record first, so every stop is listed, and not only the first. The table "What stops the transform" below gathers the cases, and MG9 R7 gives each a word, with what stands beside the key. A value that the reader of a package refuses (MG5 R7) is among them: it is found here, with every other record like it, and not one at a time by the load. An amount of money has at most 15 digits before the point, in the two banks and in the new core. None of them occurs in the two banks as they were seen. A bank in which one occurs gets a row or a rule first, by a change to this spec. | MG roadmap, principle 6; ADR 0004 point 17; MG9 R7 | The transform's tests (MG9) |
| R38 | **What the rules change of each figure.** A layer of the migration reconciliation passes when its two sides are equal after the changes that the cleansing rules state, and there is no tolerance (MG roadmap, principle 7). The table "What the rules change" below says, for each figure that a control report gives and a loaded core can be asked for, which rules change it and by what, with the figures of the two banks as seen. The figure in its first column is what the extract holds, and is no control total: the control total is the control report's, by another path, and the migration reconciliation sets the two sides against each other ([MG5](mg5-load-and-the-migration-reconciliation.md) R25 to R32): the counts in its layer `counts`, the balances and what is on hold in `totals`, the GL accounts in `trial-balance`, and the opening accrued interest in `accrued-interest`. Three things follow from the rules. The balances that are brought under each `2010-<CUR>`, with what `CR3` moved to `2040-<CUR>`, add up to the legacy bank's `2010-<CUR>`: the transform checks that before it writes a package, and stops when they do not (R37), because the migration transit account would then not come to zero and no rule would say why (ADR 0010 points 23 and 24). The sum of the opening accrued interest is the control report's sum less what `CR2` left out. And the trial balance of the new core is the legacy bank's, GL account for GL account by the table of R30, with `2010-<CUR>` and `2040-<CUR>` together against the legacy bank's `2010-<CUR>`, and with the opening accrued interest on `5010-<CUR>` and `2020-<CUR>` as the one stated difference (ADR 0010 point 30). | MG roadmap, principles 1 and 7, and section 7, rows 24 and 25; ADR 0010 points 23, 24 and 30 | Review; MG5 |

The cleansing rules (R36):

| Id | Holds for | What it does | Beside the number, it names |
|---|---|---|---|
| `CR1` | A closed account that holds nothing: its balance and its figure of interest are zero. | The account is left out. Nothing of it is brought. | The currency of the account ([MG5](mg5-load-and-the-migration-reconciliation.md) R35). |
| `CR2` | A closed account that shows a figure of interest above zero. | The account is left out, and the figure is not brought: it is interest that the legacy bank worked out and never posted (LG6 R23), and it is in neither bank's GL. Whether the bank pays it is the bank's to decide, by an operator's posting. | The figure, with its currency and the date that it is as at. The sum for each currency. |
| `CR3` | A closed account that holds a balance above zero, in whole minor units. | The account is left out, and stays closed. Its balance is brought as the bank's liability: the package says a balance for `2040-<CUR>` that is the sum of these balances in the currency, and the load books it by one opening posting (ADR 0010 point 24). The bank owes the money to the customer that the rule names. | The customer number, the currency and the balance. The sum for each currency. |
| `CR4` | A pending account: one that was applied for and never approved (LG6 R80). It has no transaction, and its balance and its figure of interest are zero. | The account is left out: the new core has no account that is not opened. | The currency of the account (MG5 R35). |
| `CR5` | An account that is taken on and whose rate is not its product's. | It is taken on under the product of its rate, by the second table of R25. | The account's rate, the product's rate, the product code that the first table of R25 gives, under which the control total counts the account (MG5 R35), and the product code that it is taken on under. |
| `CR6` | An account that is taken on and is blocked for credits alone. | It is taken on with an account freeze on all activity (R27). | |
| `CR7` | An account that is taken on and whose balance is not what its transactions give. | The package says what the transactions give as its balance, when that is at or above zero and in whole minor units. Fineract makes the same of the account the next time it books on it (LG6 R83), and the legacy bank's GL holds the same (MG6 R25). | The currency, the balance as the legacy bank shows it, the balance as it is brought, and the second less the first. The sum of those differences for each currency. |
| `CR8` | A customer none of whose accounts is taken on. | The customer is left out, and its tax number with it. | Whether the customer had an identifier of the type `IRD number`. |
| `CR9` | A customer that is brought and whose tax number is spelled. | The number is brought without its hyphens. | |
| `CR10` | A customer that is brought and has no tax number that is read or spelled. | The customer gets no tax data. A text or a number that fails is not brought. | One word: `none`, `fails` or `text`. |
| `CR11` | A customer that is brought and has the same tax number as another customer that is brought. | Nothing changes: both are brought, each with the number. The new core holds no two customers to be one (CL2 R5), and a single customer view counts each (PE7 R8). | The other customer numbers that have the number. |

What stops the transform (R37):

| Record | It stops when |
|---|---|
| An extract | The reader refuses it (R2). |
| A customer that is brought | Its number is no customer number, or is not free of the core's. Its `status` is not active. Its `legalForm` is neither of the two. Its `displayName` is empty, longer than 140 characters, or holds a control character. It has a `closedOnDate`. |
| An identifier of such a customer | Its type is not `IRD number`. Its `status` is not active. The customer has two of the type. |
| A person with tax data | The chosen rate cannot be read (the table of R23). |
| A customer that is brought, and what was withheld | A person: the legacy bank withheld from some of the accounts that are taken on, and not from others. An organisation: it withheld from one of them (R23). |
| An account | It is neither active, closed nor pending. |
| A closed account | Its balance is below zero, has a fraction of a minor unit, or has more than 15 digits before the point. Its figure of interest is below zero. It has a hold in place. It has a balance or a figure of interest, and its `currency` is neither `NZD` nor `USD`. |
| A pending account | It has a transaction, or a balance or a figure of interest that is not zero. |
| An account that is taken on | Its number is no account number, or is not free of the core's. Its `currency` is not its product's. Its product, or its product and its rate, has no row (R25), or the product is not what R25 says of one. Its `allowOverdraft` is `true`. It has no `activatedOnDate` or no `lastActiveTransactionDate`, or one of them is after `D`. Its `lastActiveTransactionDate` is not what its transactions give (R29). Its `subStatus` has no row (R27). What its transactions give is not at or above zero and in whole minor units, or has more than 15 digits before the point (R26). `CR7` holds for it, and one of its transactions that move money has an `entryType` that is neither `CREDIT` nor `DEBIT` (R16). Its figure of interest is below zero, is not as at `D`, or has more than eight decimal places or 15 digits before the point (R28). The amounts of its holds in place are not its amount on hold, or are more than its balance as it is brought. A hold in place has an amount that is not above zero, not in whole minor units, or of more than 15 digits before the point, or a reference with a control character (R27). |
| A GL account | It has a balance other than zero and no row (R30). Its `type` is not that of its row. Its balance has a fraction of a minor unit, or more than 15 digits before the point. A product names another `glCode` than `2010-<CUR>` of its currency as its `savingsControlAccount`. |
| The bank as a whole | The balances that are brought under a `2010-<CUR>`, with what `CR3` left out in that currency, are not the legacy bank's `2010-<CUR>` (R38). |

What the rules change (R38), with what the extract of each baseline held on 2026-12-31. An empty place means that no rule changes the figure. The package of each baseline confirmed every figure of it on the same day, when MG9 was built.

| Figure | The migration bank, in the extract | Changed by | Brought | The default bank, in the extract | Changed by | Brought |
|---|---|---|---|---|---|---|
| Customers | 388 | `CR8`: 27 fewer | 361 | 137 | `CR8`: 7 fewer | 130 |
| Customers with an identifier of the type `IRD number`, and then with tax data | 360 | `CR8`: 26 fewer. `CR10`: 26 fewer, 14 that fail and 12 that are text | 308, of which `CR9` names 26 | 137 | `CR8`: 7 fewer | 130 |
| Accounts | 473 | `CR1`: 39 fewer. `CR2`: 3 fewer. `CR3`: 4 fewer. `CR4`: 2 fewer | 425 | 170 | `CR1`: 12 fewer | 158 |
| Accounts under each product | Active: `SNZD` 349, `SUSD` 70, `CNZD` 3, `CUSD` 3 | `CR5`: 301 from `SNZD` to `SNZD-OLD` | `SNZD` 48, `SNZD-OLD` 301, `SUSD` 70, `CNZD` 3, `CUSD` 3 | Active: `SNZD` 125, `SUSD` 27, `CNZD` 3, `CUSD` 3 | | The same |
| Blocked accounts, and then account freezes | 6 for debits, 2 for all, 6 for credits | `CR6`: the 6 for credits | 6 on debits, 8 on all activity | None | | None |
| Balances, NZD | 3,942,377.215 | `CR3`: 15.12 less. `CR7`: 18,100.715 more, over 8 accounts | 3,960,462.81 | 2,421,927.74 | | The same |
| Balances, USD | 2,050,182.055 | `CR7`: 0.005 less, over 1 account | 2,050,182.05 | 1,755,910.50 | | The same |
| `2040-NZD` | Nothing | `CR3`: 15.12 | 15.12 | Nothing | | Nothing |
| Amounts on hold | NZD 16,614.44 on 26 accounts, USD 6,567.93 on 4 | | The same, as 30 holds | NZD 11,533.19 on 5, USD 6,099.33 on 2 | | The same, as 7 holds |
| Interest earned and not posted | NZD 1,186.47, USD 112.01 | `CR2`: NZD 1.53 and USD 1.16 less | NZD 1,184.94, USD 110.85 | NZD 439.74, USD 37.75 | | The same |
| `2010-<CUR>` of the legacy bank | NZD 3,960,477.93, USD 2,050,182.05 | | `2010-NZD` 3,960,462.81 and `2040-NZD` 15.12. `2010-USD` 2,050,182.05 | NZD 2,421,927.74, USD 1,755,910.50 | | The same |

`CR11` changes no figure: it names four customers of the migration bank, in two pairs, and none of the default bank.

### Tests, time and documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R39 | **Tests from files.** The verb, the reader and the findings are tested from extracts that the tests write: a helper of `Migration.Extract.Tests` writes records as lines, and the manifest over them, in the form of MG4 R24 and R25, into a folder of the test's own under the system's folder for temporary files. No test of the profile needs a Fineract or the Fineract stand-in. One test alone makes its extract by the verb `extract` from the stand-in, to show that `profile` reads what `extract` writes. The three types of R10 to R12 are tested as domain code, with the examples of their rules. No test reads a file of `legacy/`, and none is given a dirty data list (MG6 R31). | MG roadmap, principle 11; SK1 R9 | Tests |
| R40 | **A legacy-bank check.** `Migration.Extract.Tests` has one more legacy-bank check, under the variables of CH9 R36 (MG4 R31). It makes an extract of the bank that Fineract holds, profiles it twice, and shows that the two profiles are the same, that each `records` line gives the number of lines of its file, and that the bank has left the core's serials free. It holds no figure of a bank. CI sets neither variable. | MG roadmap, principle 11; MG4 R31 | Legacy-bank checks |
| R41 | **How long.** A data profile of the migration bank is expected to take less than two seconds: 5,600 records, read once and held in memory. The figure is expected, not tested. It was seen to take about half a second, by hand, and the guide says so. | MG roadmap, closing demo, step 4 | By hand |
| R42 | **Documents.** [../guides/migration-tool.md](../guides/migration-tool.md) gets the verb `profile`: how it is run, what a data profile holds, in one table of its lines and one of its findings, that it holds no name and no tax number and is kept outside the repository all the same, and what each refusal means. The other documents change as the table at the end of this spec says. | MG roadmap, section 9 | Review |

### What was found in the two banks

Seen on 2026-12-31 (R19), by reading the files of two extracts that were made on 2026-12-30, each of a baseline, as at 2026-12-05. That of the migration bank has the SHA-256 `49481a9f93ef8d3d7cdac3e25697438a90607104d91f8660529f9f17e7e1ff08` as the figure of its manifest, and that of the default bank `3cd71f88c187b9e34481c8b9bb169e14ac5834dc4eac1a6a50fe6edc31503ea1`. Neither bank was read, and nothing was written. The figures were worked out by a script that is not in the repository. The verb confirmed them when it was built, on the same day: a new extract of each baseline, put back into a Fineract, had the same SHA-256, and its data profile gave every figure of the first table and of the members below that a profile holds. The rest of the list was worked out from the files once more. The records that the findings name are those of the dirty data list, but for what the third table says. The packages that MG9 made of the two extracts agree with this section too: the nine accounts that `CR7` names are the two below zero and the seven with a fraction of the dirty data list.

The records, and the findings:

| | The migration bank | The default bank |
|---|---|---|
| `records` of `accounts.jsonl` | 473 | 170 |
| of `customers.jsonl` | 388 | 137 |
| of `gl-accounts.jsonl`, `products.jsonl`, `taxes.jsonl` | 16, 4, 2 | 16, 4, 2 |
| of `identifiers.jsonl` | 360 | 137 |
| of `transactions.jsonl` | 4,357 | 1,726 |
| `customer-number-unread`, `customer-number-issued` | 0, 0 | 0, 0 |
| `same-tax-number` | 2 | 0 |
| `same-name` | 50, in 44 groups | 6, in 5 groups |
| `no-tax-number` | 28 | 0 |
| `tax-number-spelled` | 27 | 0 |
| `tax-number-fails` | 15 | 0 |
| `tax-number-text` | 14 | 0 |
| `no-account-in-use` | 27 | 7 |
| `account-number-unread`, `account-number-issued` | 0, 0 | 0, 0 |
| `rate-not-products` | 337: 301 active, 34 closed, 2 pending | 0 |
| `state-unknown` | 2, both `submitted.and.pending.approval` | 0 |
| `blocked` | 14: 6 `blockDebit`, 6 `blockCredit`, 2 `block` | 0 |
| `closed-with-balance` | 4, with 0.81 to 9.98, NZD 15.12 together | 0 |
| `closed-with-interest` | 3, with 0.37 to 1.53 | 0 |
| `balance-below-zero` | 2, with -344.54 and -224.14 | 0 |
| `balance-fraction` | 7, each with a digit in the third decimal place | 0 |
| `balance-not-transactions` | 9: those two and those seven | 0 |
| `on-hold-not-holds` | 0 | 0 |
| `accounts-not-gl` | 2: `2010-NZD` by 18,100.715, `2010-USD` by 0.005 | 0 |
| `unused-a-year` | 7, last used from 2025-03-22 to 2025-09-09 | 0 |
| `last-use-not-transactions` | 0 | 0 |
| `back-dated` | 22 accounts, one transaction each | 0 |
| `undone` | 17 accounts, one transaction each | 0 |

What the members of the migration bank hold beyond that, as far as the mapping was written from it:

- **Customers.** Every customer is active, and none has a `closedOnDate`. Three are entities and 385 are persons. The `displayName` of every person is its `firstname`, a space and its `lastname`, and that of every entity is its `fullname`. The names are 8 to 24 characters long, in three shapes: `Aa Aa` 380 times, `A A` five times, and `Aa Aa 9 Aa` for the three corporate customers. The earliest `activationDate` is 2025-03-22: seven customers are dated before the first business date.
- **Identifiers.** Each is of the type `IRD number` and active, and no customer has two. The keys have three shapes: `9` 319 times, of which 304 are read and 15 fail; `9-9-9` 27 times, each of them spelled; and `a a A9` 14 times. The three entities each have a number that is read. The 28 customers with none are persons.
- **Accounts.** 425 are active, 46 closed and 2 pending. 385 are on `SNZD`, 82 on `SUSD`, and 3 each on `CNZD` and `CUSD`. Each has the currency of its product, and none allows an overdraft. The rates are 3.65 on 337 accounts and 4.38 on 48, all on `SNZD`, whose product says 4.38; 1.825 on the 82 of `SUSD`; and 0 on the six corporate accounts. An ordinary customer has one account or two, and each entity two.
- **Closed accounts.** 36 of the 46 have no transaction, and 3 more have nothing but an interest posting of zero: these 39 hold nothing. The other 7 are the four with a balance and the three with a figure of interest. No closed account has a hold in place. The four customers whose closed account holds a balance have no other account.
- **Balances.** But for the nine accounts of `balance-not-transactions`, every account's balance is what its transactions give, and the sums that Fineract keeps of an account's deposits, withdrawals, interest and tax are those of its transactions. What the transactions of those nine give is above zero and in whole minor units for each. With it, the accounts of each currency add up to the running balance of `2010-<CUR>`.
- **Interest.** 408 active accounts have a figure as at 2026-12-05. The other 17 have no date and a figure of zero: the six corporate accounts, and eleven accounts that hold nothing. No figure is below zero, and none has more than two decimal places. The highest is 13.16.
- **Holds.** 239 holds, of which 209 were released. The 30 in place are on 30 active accounts, one each, from 1.60 to 9,962.45, and each has an external id. One of the two accounts that are blocked for all activity has a hold in place.
- **Transactions.** 1,749 deposits, 1,124 withdrawals, 524 interest postings, 512 of tax, 239 holds and 209 releases, and no other type. 19 are reversed: 11 deposits, 6 withdrawals, and one interest posting with its tax, which Fineract made anew. Twelve interest postings are of zero. No amount has more than two decimal places. Every interest posting and every tax has no external id, and neither have seven withdrawals, which are those of a closing.
- **The GL.** Eight GL accounts have a running balance, and the eight named "Not used" have none. For each currency the debits equal the credits. `5010-<CUR>` is the sum of the interest postings of its currency, and `2030-<CUR>` that of the tax.
- **Products and tax.** The four products of LG2 R7, each with the decimal places 2, cash accounting, and the same four codes of interest. Two tax groups with one component each, at 17.5.

What the profile found, set by hand against what the legacy tooling says it made (`dirt 2026-12-05 migration`, MG6 R31), which the migration tool is never given:

| Kind of MG6 R30 | Made | Finding | Found |
|---|---|---|---|
| `rate-changed` | 335 | `rate-not-products` | 337: the two applications that were never approved were made at 3.65 too. |
| `long-unused` | 7 | `unused-a-year` | 7. Each was dated 453 days or more before the open date. |
| `closed-with-interest`, `closed-with-balance` | 3, 4 | The findings of the same words | 3, 4 |
| `blocked` | 14 | `blocked` | 14 |
| `never-activated` | 2 | `state-unknown` | 2 |
| `undone`, `back-dated` | 17, 22 | The findings of the same words | 17, 22 |
| `same-person` | 7 | `same-tax-number`, `same-name` | 2 by the tax number. All 7 are among the 50 of `same-name`, with 43 that share a name by chance, and two of the seven name a third customer as the lowest of their group. The five that only a name gives away are the five in capital letters with no tax number, and nothing in an extract proves it. |
| `no-tax-number`, `tax-number-fails`, `tax-number-spelled`, `tax-number-text` | 28, 15, 27, 14 | The findings of the same words | 28, 15, 27, 14 |
| `below-zero`, `fraction` | 2, 7 | `balance-below-zero`, `balance-fraction` | 2, 7 |

What these rules do not see:

- **Two customers who are one person and show it by nothing.** A second number with the same names in capital letters and no tax number looks like 43 other customers who share a name. The profile lists all of them, the mapping brings all of them as they are, and `CR11` names only those with one tax number. Whoever has to know reads the list and asks the customers.
- **Which of two figures is right.** `CR7` takes what the transactions give, because three records of Fineract's say it and one says otherwise. It does not prove that the transactions are right. It names each account with both figures, so that a person can look at each before a migration that matters (CO3).
- **Whether a customer would choose 17.5%.** The rate is what the legacy bank withheld from everybody. It is not what each person told the bank. A customer for whom it is wrong tells the bank, and an operator sets tax data from that day (PE4 R19).
- **Why an account was blocked, and why a hold was placed.** The extract holds neither reason. A freeze and a hold of the new core each say only that they were taken on.
- **A block on credits that becomes a block on all activity** stops debits that the legacy bank allowed. `CR6` names each account, and an operator lifts the freeze, or places one on debits, when the reason is known.
- **The interest of `CR2`, and the money of `CR3`.** The first is in no GL and is not brought: three customers were not paid interest that Fineract worked out. The second is brought as a liability with no account behind it, and the report of `CR3` is the only place that says whose it is.
- **A product of the new core that pays another rate than R32 says.** The mapping names a product by its code. The load holds the rate of each product to the rate that the package names for it, and is refused when they differ (MG5 R14). Of a product that the package names with no rate, which is a corporate one, neither the load nor the parallel run holds the rate to R32 (MG8, "What these rules do not see").
- **`SNZD-OLD` after the migration.** Nothing in the new core stops an operator from opening an account under it.
- **The day on which a back-dated deposit was booked** (R29). The mapping takes the date that the transaction carries. An account whose last deposit was back-dated counts as unused since a day that is up to some weeks before the customer acted.
- **The 365 days of `unused-a-year`.** It is a figure of the legacy side, and not read from a product. How many accounts the first close makes dormant is said by the new core, after a load.
- **A member that the legacy bank does not use.** The mapping has rows for what the extract of MG4 holds. A bank that keeps an address, a second identifier or a fee is another extract and another mapping (CX4).
- **An extract that a hand changed with its manifest** (MG4, "What these rules do not see"). The reader holds the files to the manifest, and the records to each other, and to nothing outside the extract.
- **A larger bank.** The reader holds every record in memory, as the extract did.
- **Whether a tax number is a real person's** (MG6, "What these rules do not see"). A data profile holds none.

## Domain types

In `Migration.Extract`, all its own, and none of them public: the one public type of the project is still the one that offers its verbs (MG4 R2).

| Type | What it is | What it keeps |
|---|---|---|
| An extract as read | `D`, the SHA-256 of the manifest, and the records of each of the seven files (R2). | It exists only when the files were held to the manifest, every line was a record of its table, and the records name each other rightly. An amount is a decimal that was read from text. |
| The kind of a member | Key, code, date, amount or text, for each member of each file (R6). | Every member of MG4's tables has one, written once. No kind is worked out from values. |
| The shape of a text | The text with its runs of letters and digits made `A`, `a` and `9` (R7). | It holds no letter and no digit of the text. The same text gives the same shape. |
| A customer number, as the legacy side reads it | `C` and six digits, and whether it is free of the core's (R10). | It is made only from a text of that form. |
| An account number, as the legacy side reads it | An account number of the bank, with its serial, and whether it is free of the core's (R11). | It is made only from a text that New Zealand's rule reads. It issues nothing. |
| A tax number, as the legacy side reads it | What R12 says of a text: read or spelled, with the number, or fails, or text. | Exactly one of the four. The number is the digits with no zero before them. Its text is in no message. |
| A finding | A word, and the records that were found, each with its key and what the table of R13 names beside it (R13). | The findings are the twenty-five of the table, in its order. A finding changes no record. |
| The data profile | The lines of R5, as text. | The order of R5's table. No value of a text member. The same extract gives the same bytes. |
| What `profile` found | Written, with the SHA-256 of the file; or refused, with the reason; or failed. | Exactly one of the three. Only the first has written a file. |

## Test list

The tests are in `tests/Migration.Extract.Tests`, and those of the command in `tests/Migration.Tests`. **The small extract** is one that a test writes (R39), as at 2026-12-05, with nothing to find: the two savings products and their two tax groups, the GL accounts that they name, each with a running balance; three customers, a person, a second person and an entity, each with a tax number that is read; and four active accounts, whose balances are what their transactions give and add up to their GL accounts, one of them with a hold in place, and from those of the two persons alone is tax withheld. Each test below changes that extract for its case. The R of each heading is the rule that the tests hold.

### R1 The verb

- `profile` with no argument, with one, and with three: each exits with `2`, standard error names both verbs, and no file was made.
- `profile <extract> <file>` on the small extract exits with `0`. Standard output has the four lines of R1 in their order, and the SHA-256 of its last line is that of the file.
- With no environment variable set at all, the verb is carried out.
- `extract` with no folder still exits with `2`, and its usage now names `profile` too.

### R2 Reading an extract

- Each of these is refused, with `1`, a message that names the file, and no data profile: a folder with no `extract.json`; a manifest of the form `2`; a manifest that names six files, and one that names an eighth; a data file that is missing; one with a byte changed, so that its SHA-256 differs; one with a line added and the size of the manifest left as it was.
- Each of these, with a manifest that agrees with the files, is refused, and the message names the file and the number of the line: a line that is no JSON; a record with a member missing, with one too many, and with two in another order; an amount that is a JSON number; a date `05/12/2026`; a `reversed` that is a text.
- Each of these is refused: a customer with an empty `externalId`; two accounts with one `externalId`; an identifier of a customer that the extract does not have; an account on a product that it does not have; a transaction of an account that it does not have.
- A refusal for a line of `customers.jsonl` whose `displayName` is `Zoë O'Neil`, and one for an identifier whose key is `49091850`: neither output holds that name or that key.
- After a profile, and after a refusal, the folder of the extract holds the files that it held, with the same bytes.
- An extract that `extract` wrote from the Fineract stand-in that holds MG4's small bank is read, and its data profile is written.

### R3, R4 The file, and the same profile

- A file that exists; a file in a folder that does not exist; a file in a folder that holds an entry `.git`, and one below such a folder; a file in the folder of the extract: each is refused, with `1`, and nothing was read of the extract.
- Where the system has such permissions, the file is for its owner alone.
- An extract that is refused by R2 leaves no file.
- Two profiles of one extract are the same, byte for byte. So are the profiles of two extracts that hold the same records and were written into two folders.
- The data profile holds the SHA-256 of the manifest's bytes, and neither of the two paths.

### R5 to R8 The form, the members and the shapes

- The data profile of the small extract is UTF-8 with no byte order mark, and every line ends with a line feed. Its first three lines are `data-profile 1`, `extract` with the SHA-256, and `as-at 2026-12-05`. Then come seven `records` lines, in the ordinal order of the file names.
- It has one `member` line for each member of each of MG4's seven tables, in the order of R6, each with the kind of the table "The kind of each member".
- **A key.** With the customers `C000004`, `C000005` and `C000006`: `keys customers.jsonl externalId 3 C000004 C000006`. With one interest posting among the transactions, whose `externalId` is empty: the `member` line of that member says `empty 1`, and its `keys` line counts only the values that are there.
- **A code.** With two accounts active and one closed: two `value` lines of `status`, each with its number. A `taxGroup` of `Withholding tax (NZD)` is written to the end of its line. `withHoldTax` has `true` and `false`. A product's `accountingMappings` gives one value for each pair, such as `savingsControlAccount=2010-NZD`.
- **A date.** `dates accounts.jsonl closedOnDate` gives the one closing date twice, and `empty` the number of accounts that are not closed. A member that is empty everywhere has its `member` line and no other.
- **An amount.** Balances of `-37.500000`, `0` and `4919.204000`: `amounts accounts.jsonl accountBalance -37.5 4919.204 below-zero 1 places 3`.
- **A text.** Names `David White`, `DAVID WHITE`, `Zoë O'Neil` and `Demo Corporate 1 Limited`: `lengths` 10 to 24, and the shapes `A A`, `Aa A'Aa`, `Aa Aa` and `Aa Aa 9 Aa`, each once, in that order.
- **The shape**, as domain code: the examples of R7; an empty text has an empty shape; `a1B2` has `a9A9`; a text of spaces is itself.
- **No name, no tax number.** With a customer `Zoë O'Neil` whose key is `applied for C000123`, and a second whose key is `49-091-850`: no line of the data profile and neither output holds `Zoë`, `Neil`, `applied` or `091`.

### R9 to R12 The bank's numbers

Domain tests, with no extract.

- **A customer number.** `C000001` and `C100000` are read and free. `C100001` and `C999999` are read and not free. `c000001`, `C00001`, `C0000001` and `D000001` are not read.
- **An account number.** The examples of R11. Each of the six account numbers of the corporate customers (LG3 R6) is read and free. A number with a base of `0990000` is not read.
- **A tax number.** The examples of R12, each with the one answer of four. `049091850` is read as `49091850`. `--49091850` is spelled. An empty text is text.
- The architecture test passes: `Migration.Extract` still references no project, and has one public type.

### R13 to R18 The findings

- The data profile of the small extract has twenty-five `findings` lines, in the order of R13's table, each with `0`, and no `found` line.
- **Numbers.** A customer `C100001`, one `X1`, an account `99-0001-0500007-000` and one whose check digit is wrong: each is found by its finding, and by no other of the four.
- **The same tax number.** `C000004` with `49091850`, `C000005` with `49-091-850` and `C000006` with `049091850`: `found same-tax-number C000005 C000004` and `found same-tax-number C000006 C000004`, and no line for `C000004`. Two customers that both hold `applied for` and a text are not found.
- **The same name.** `David White`, `DAVID WHITE` and `david white` as three customers: two lines, each naming the lowest number. `David White` and `David  White`, with two spaces, are not the same.
- **Tax numbers.** A customer with none; one with `49-091-850`; one with `136410133`; one with `applied for C000007`: each is found once, by its own finding. A customer with an identifier of the type `Passport` alone is found under `no-tax-number`.
- **No account in use.** A customer whose one account is closed; one whose one account is pending; one with no account: each is found. A customer with one closed and one active account is not.
- **The rate.** An account at `3.650000` on a product at `4.380000` is found, with `3.65 4.38`. One at `4.38` on a product at `4.380000` is not.
- **States.** A pending account is found under `state-unknown`, with `submitted.and.pending.approval`. An account with the status `savingsAccountStatusType.rejected` is found, with `rejected`. An account blocked for credits is found under `blocked`, with `blockCredit`, and one with a sub-status `dormant` with that word.
- **Closed.** A closed account with a balance of `0.870000` is found under `closed-with-balance`, one with a figure of `1.530000` under `closed-with-interest`, one with both under both, and one with neither under neither.
- **Balances.** An account with `-37.500000` whose transactions give 7,970.95 is found under `balance-below-zero` and `balance-not-transactions`, the second with `-37.5 7970.95`. One with `4919.204000` whose transactions give 4,919.20 is found under `balance-fraction` and `balance-not-transactions`. One with `100.000000` whose transactions give 90.00 is found under the third alone.
- **What the transactions give.** An account with a deposit of 100.00, a withdrawal of 30.00, an interest posting of 1.00, a tax of 0.18, a hold of 20.00 in place, a hold of 5.00 and its release, and a reversed deposit of 500.00 gives 70.82: with that balance it is not found, and with 570.82 it is.
- **Holds.** An amount on hold of `20.000000` beside one hold in place of 20.00 is not found. Beside none, and beside a hold of 20.00 that was released, it is found, with `20 0`. An amount on hold of `null` beside no hold is not found.
- **The GL.** With accounts under `2010-NZD` that add up to 1,000.00 and a running balance of `1000.000000`, the GL account is not found. With a closed account that holds 0.87 more, it is found until the running balance is `1000.870000`. A GL account that no product names as its control account is never found.
- **Unused.** As at 2026-12-05: an active account last used on 2025-12-06 is found, and one last used on 2025-12-07 is not. A closed account last used in 2024 is not found.
- **The last use.** An account whose `lastActiveTransactionDate` is the date of a withdrawal that is reversed is found, with both dates. One with no deposit and no withdrawal, whose date is its `activatedOnDate`, is not.
- **Back-dated and undone.** An account with two deposits whose `submittedOnDate` is after their `date` is found, with `2`. An interest posting dated 2026-12-01 and submitted on 2026-12-03 does not make its account found. An account with one reversed withdrawal is found under `undone`, with `1`, and one with only a reversed interest posting is not.
- **Decides nothing.** An extract with every finding above is profiled: the verb exits with `0`, and the `records` lines give the numbers of lines of the files.
- The `found` lines of each finding are in ordinal order, and the standard output's `found` line gives their number.

### R19, R33 What was found

No automated test. They are shown by hand, in the last step of the build:

1. With a baseline of the migration bank and the four variables of MG4 R6: `extract` into a folder outside the repository. Its last line gives the SHA-256 of "What was found in the two banks". Where it gives another, the legacy tooling has changed what it builds, and the section is written anew from this extract.
2. `profile` of it, into a file outside the repository. It exits with `0`. Each `records` line and each `findings` line is set against the table of that section, and the lines of the members against its list. The time is noted (R41).
3. `profile` again, into a second file: the two files are the same.
4. `dirt 2026-12-05 migration`, by the legacy tooling: the numbers of its kinds are set against the findings, by the third table of the section.
5. The same four steps, without the fourth, for a baseline of the default bank.
6. One byte of `accounts.jsonl` is changed in a copy of an extract: `profile` exits with `1` and names the file.
7. With the variables of CH9 R36 set, the legacy-bank check of R40 passes.
8. A figure that differs is corrected as R19 says.

### R20 to R38 The mapping, and the cleansing rules

No code of MG2, and so no test of it: for review. The transform's tests are written from these rules and their tables (MG9), and the tables "What the rules change" and "What was found in the two banks" give them the figures of the two banks.

### R39 to R42

R39 is the form of the tests above. The check of R40, with both variables set, against a baseline of either bank:

- Without `MYBANK_TEST_FINERACT`, and with it and without the password, it is reported as skipped, with a reason that names the variable.
- An extract is made, and two profiles of it are the same. Each `records` line gives the number of lines of its file. `findings customer-number-issued 0` and `findings account-number-issued 0`.

R41 and R42 have no automated test.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. After every commit but a red one, `dotnet test` passes at the root.

1. **Reading an extract, and the verb** (R1 to R4): the reader, the verb with its arguments and its file, and a data profile of its first three lines and its `records` lines. MG4 R5 changes in the green commit. Red, then green.
2. **Members, kinds and shapes** (R5 to R8). Red, then green.
3. **The bank's numbers, as the legacy side reads them** (R9 to R12). Red, then green.
4. **Findings of customers and tax numbers** (R13, R14, R18). Red, then green.
5. **Findings of accounts** (R15). Red, then green.
6. **Findings of money** (R16). Red, then green.
7. **Findings of time** (R17). Red, then green.
8. **The legacy-bank check** (R40). A test and no production code: written, shown to be skipped without each variable, and passed once against a baseline.
9. **Wiring: how to work** (R19, R41, R42). The guide, and the eight steps shown by hand, with the figures set against this spec.

`Migration.Extract` still declares no package.

MG2 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md) | Section 7, rows 16 to 18 and 20, which this spec decides, and row 29, which the user decided with it. The tracking table, and section 9. |
| With this spec | [../glossary.md](../glossary.md) | The terms "Data profile" and "Finding". |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| Step 1 | [mg4-the-extract.md](mg4-the-extract.md) | R1, R2 and R5: the second verb, and that it has no setting. R25 and R28: the one reader, and what it holds an extract to. "MG4 leaves these to later items": what MG2 took up. |
| Step 3 | [pe4-rwt-and-what-is-reported-to-inland-revenue.md](pe4-rwt-and-what-is-reported-to-inland-revenue.md), [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md) | PE4 R9, and CL2 R6 and R10: that the legacy side reads the same forms by code of its own, and that the new core is still the one that decides. |
| Step 9 | [../guides/migration-tool.md](../guides/migration-tool.md) | The verb `profile`, and the time seen. |
| When MG2 lands | [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [lg3-the-generator.md](lg3-the-generator.md), [mg6-the-bank-that-is-migrated-and-its-dirty-data.md](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) | CL2 R6 and R10: the serials, confirmed for both banks. LG3 R7 and R8: what the data profile found of names that repeat and of customers with no account in use. MG6, "MG6 leaves these to later items" and "What these rules do not see": what becomes of each kind, by which cleansing rule. |
| When MG2 lands | [pe1-products.md](pe1-products.md), [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md), [lg2-reference-data.md](lg2-reference-data.md) | PE1 R25 and CL3 R29: the products and the chart of a core that is loaded, which are R32's. LG2 R7 and R8: which product of the new core each of the legacy bank's becomes. |
| When MG2 lands | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | Point 17: the cleansing rule for an amount that a package may not hold is `CR7`, and what it does not put right stops the transform. |
| When MG2 lands | [../adr/0010-what-a-migration-brings-into-the-new-core.md](../adr/0010-what-a-migration-brings-into-the-new-core.md), Amendments | Point 21: no account is brought with a balance below zero. Point 24: the one rule that leaves money out, `CR3`, and its GL account. Point 26: what a customer and an account keep. Point 34: the tax data of a migrated customer. Point 35: how the day is read. |
| When MG2 lands | [../glossary.md](../glossary.md), [../overview.md](../overview.md) | "Mapping spec", "Data profiling" and "Cleansing rule", as built, and "Migration tool", with its second verb. Section 4.6: that the profile is made and the mapping written, and what became of each kind of dirty data. |
| When MG2 lands | [../README.md](../README.md), [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md) | "Current work", the tracking table, and rows 16 to 18 and 20, with what was confirmed. |
