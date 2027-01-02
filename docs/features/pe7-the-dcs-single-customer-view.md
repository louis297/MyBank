---
title: "PE7: The DCS single customer view"
status: accepted
language: en
created: 2026-12-26
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/README.md
  - docs/roadmaps/pe-products-and-eod.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0007-operator-routes.md
  - docs/adr/0009-accrual-interest-payment-and-withholding-tax.md
  - docs/operator-routes.md
  - docs/guides/local-run.md
  - docs/guides/using-the-bank.md
  - docs/consumers/mywealth.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/pe1-products.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
---

# PE7: The DCS single customer view

The seventh item of the [PE roadmap](../roadmaps/pe-products-and-eod.md), and the one that is optional. It builds what row 30 of section 7 of that roadmap describes: for each customer, the deposits that New Zealand's Depositor Compensation Scheme would protect, added up, and the part of them within the scheme's limit. It relies on [CL2](cl2-customers-and-accounts.md) for customers, accounts and a rule that is replaceable; on [CL7](cl7-postings-to-an-account.md) for the kept balance and for a picture; on [CL5](cl5-holds-account-freezes-and-account-states.md) for the account states; on [PE2](pe2-accrual-and-interest-payment.md) for the accrued interest and for rounding; on [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) for the pattern of a rule of New Zealand's that is kept apart inside `Core.Interest`; on [ADR 0001](../adr/0001-modules-and-hosts.md) points 14 and 16 to 22 for the core projects and for domain code; on [ADR 0002](../adr/0002-database-and-schema-management.md) point 40 for a read that is one picture; on [ADR 0004](../adr/0004-money-currency-and-rounding.md) points 5, 23 to 25 and 29 for currencies and rounding; and on [ADR 0007](../adr/0007-operator-routes.md) for operator routes.

This spec was written on 2026-12-26, when PE5 had landed, and was accepted on 2026-12-27.

## Summary

PE7 lets an operator read what the bank owes each customer in the words of a deposit protection scheme. After it the new core has a protection rule, which says which account is a protected deposit, what of it counts, and what the limit of the scheme is. The first rule is New Zealand's Depositor Compensation Scheme: an account in NZD is protected, its balance and its accrued interest count, before tax, nothing that the customer owes is set off against them, and the limit is NZD 100,000 for each customer. The single customer view of a customer lists its accounts with what the rule says of each, adds the protected deposits up, and gives the part within the limit and the part above it. It is read for one customer, or for every customer, 100 at a time. It is a read: it writes nothing, keeps no figure, and changes no rule of the bank.

It adds:

- in `Core.Accounts`: a read of customers with their accounts and the balance of each, of one customer or of a page of customers;
- in `Core.Interest`, in a namespace of its own: the protection rule, as an interface, and New Zealand's rule; the single customer view, as domain code; and its two reads;
- two operator routes in the table of `Core.Interest`;
- in both hosts: the protection rule that the core is composed with;
- in `Testing`: the protection rule that a test's core is composed with.

It adds no project, no schema script, no table, no setting, no health check and no step of EOD. So this spec has no section "Tables".

It leaves these to later items:

- the file that the Reserve Bank would ask for, the single depositor view, and being able to give it within 24 hours: not planned. The standard that asks for it is a draft, and comes into force on 1 December 2028 ("What was found while this spec was written"). PE7 builds the figures, as a read, as PE4 built those of a tax report;
- what that file holds and the bank does not: a depositor's contact details and date of birth, why a depositor is not eligible, the people who may act for a depositor, another account to pay to, and what help a depositor needs. The bank holds a customer number, a customer kind and a name (CL2 R5);
- who is not an eligible depositor: not built. The scheme leaves out other deposit takers, insurers, government agencies, and the directors and associated persons of the bank itself. The core holds nothing that says so of a customer, and takes every customer as eligible (R8);
- an account of two customers, a deposit that is held on trust, and a deposit that is held for someone else under one of the arrangements that the scheme looks through: not planned. An account has one customer (CL2 R11), and the bank does not know whose money a corporate customer holds (R8);
- one person who is two customers: a migration can bring one. [MG2](mg2-data-profiling-and-the-mapping-spec.md) R36 brings both and names them (`CR11`), and nothing in the new core joins them. In the new core nobody opens a customer twice on purpose;
- the view as it was at a moment in the past, or at the close of a business date: not built. The view is as the books stand (R6). An account's accrued interest at a past moment is not kept as a figure;
- the totals of the bank, such as all that the scheme would cover: not built. Nothing in the documents that were read asks a deposit taker for one;
- an amount in NZD for a deposit in another currency: not planned. Nothing converts (ADR 0004 point 5), and the scheme protects no such deposit;
- whether an account is frozen or has money on hold, in the view: not built. The read of an account gives both (CL2 R13), and neither changes what is protected (R3);
- the list of protected products that a deposit taker publishes (Deposit Takers Act 2023, section 193), the levy that it pays to the scheme, and anything that a customer is told: not planned;
- the view through the outward contract: none. Nothing above the new core changes (PE roadmap, principle 16).

### The choices the roadmap left

This spec decides row 30 of section 7 of the PE roadmap, and the bullets of its item PE7.

| Choice | Decided | Rule |
|---|---|---|
| Whether accrued interest counts (row 30) | It does. The Act says that the amount of a protected deposit is the principal and the "accrued interest for the debt security as at that time". It counts before tax: no tax is worked out from accrued interest (ADR 0009 point 37), and the Reserve Bank's draft asks for it "before tax". | R4 |
| How accrued interest becomes money | For each account, rounded half away from zero, and counted when that is above zero: what an interest payment would pay now (PE2 R27). Neither the Act nor the regulations name a mode. A draft guideline for the file names bankers rounding, and is not in force. | R4 |
| A balance below zero, and accrued interest below zero | Each counts as zero, and neither is set off against another account. The Act has what a depositor owes the deposit taker "disregarded". | R4 |
| Which accounts are protected (row 30) | Every account in NZD that is not closed, whatever its product and its state. An account in another currency is not protected, and is still in the view, marked so. The row has only the accounts in NZD in the view. | R3, R5 |
| A dormant account, a frozen one, and money on hold | Each counts in full, by the balance and not by the available balance. Nothing that was read leaves one out. | R3 |
| A closed account | It is not in the view. It holds no money, and what its accrued interest was is never paid (ADR 0009 point 29). | R5 |
| Who a depositor is (row 30) | One customer is one depositor, as suggested, and every customer is taken as eligible. | R8 |
| What is the edge's, and what the kernel's (row 30; principle 9) | The edge is a **protection rule**, behind one interface: its limit, which also names the currency of the scheme, whether an account is protected, and what of it counts. The kernel adds up, and takes the lesser of the sum and the limit. The tests have a second rule. | R2, R5 |
| What the rule is asked of the customer | Nothing. The scheme's exclusions are by who a depositor is, and the bank holds nothing by which it could tell (R8). The first rule that decides by the customer adds the question. | R2 |
| Whose code it is (row 2) | `Core.Interest`'s, apart by the namespace `MyBank.Core.Interest.Protection` and by the interface of the rule, as tax is. The view needs the accrued interest, which only `Core.Interest` reads. No project is added. The other way is a core project of its own above `Core.Interest`, with an amendment of ADR 0001, a test project and a group in CI, for one read. | R2, R6 |
| What `Core.Accounts` gives | A read of customers with their accounts, each with its state and its kept balance, by the customer number. It learns nothing of a scheme. | R1 |
| One read or many (item PE7) | Two: the view of one customer, and the views of the customers after a customer number, 100 at most. Each is one picture. | R6, R7 |
| What "one picture" holds (item PE7) | One answer. A run of pages is as many pictures as it has pages, and is of one moment only while nothing posts. | R7 |
| What the view says of the business date | Nothing. It gives, for each account, the business date of its last accrual, which is what its accrued interest is as at. No read of the books carries the business date yet (PE3 R23). | R6 |
| What is kept | Nothing. The view is worked out at each read from the balance rows and the interest rows. So it has no second path of its own: the comparison of the subledger with the GL and the comparison of interest hold what it reads (principle 7). | R6 |
| The name | "Single customer view", as the roadmap and the glossary have it. New Zealand's documents say "single depositor view", for a file. The bank's read is by customer, and is no such file. | R6 |
| The routes (row 6) | `GET /operator/core/customers/{customerNumber}/single-customer-view` and `GET /operator/core/single-customer-views/{afterCustomerNumber}`. | R10 |

Three of these differ from the suggestion of row 30, or add to it. The row has a read "of the balances of its accounts in NZD": here an account in another currency is in the view too, as not protected, so that a reader sees what the scheme leaves out. The row has the limit and the currency be the edge's: here what counts of an account is the edge's too, because whether interest counts and whether a debt is set off differ from scheme to scheme. And the row has one read: here there is a second, in pages, because a view of each customer is of use only when every customer can be read.

### What was found while this spec was written

No code was changed for this spec. The figures of the tables "What counts of an account, by hand" and "The single customer view, by hand" were worked out by hand from R4, R5 and PE2 R15, and each was then checked with a calculator of decimal numbers that shares nothing with the bank. The rest was read in the repository, and in the documents of the first point.

- **What was read of New Zealand's rule**, on 2026-12-26. The Deposit Takers Act 2023, version as at 2 November 2026: sections 191 to 194, 202 to 209, 216 to 218 and 225. The Deposit Takers Regulations 2025 (SL 2025/1), as made on 28 January 2025: regulations 5 to 8, and schedule 2. The Deposit Takers Act Commencement Order 2025 (SL 2025/2), clause 2. Three documents of the Reserve Bank's consultation of October 2025, each a draft: the exposure draft of the Deposit Takers (Depositor Compensation Scheme) Standard 2027, version 14.0; its guidance note, "GN XX.1", part 4; and the "DCS Data Submission Guidelines", sections 1 to 3 and appendices B and D. No copy of them is in the repository.
- **What was not read.** The Reserve Bank's own pages on the scheme: its site refused the request on the day. A later form of the standard, which the Reserve Bank is said to have published in September 2026: only a search result names it. The definition of a "call debt security", which is in the Financial Markets Conduct Regulations 2014. So what this spec says of the file and of the standard is from a draft of October 2025, and R3 and R4 rest on the Act and the regulations alone.
- **The limit is in the Act**, and is as the roadmap summarised (section 7, row 30). Section 203(1): the compensation is "the lesser of" the total of the depositor's protected deposits "as at the quantification time" and "$100,000 or a temporary high balance limit (if any)". Section 203(2): the limit "applies regardless of the number or amount of deposits". Section 202(1) has it for the deposits "placed with a licensed deposit taker", so it is for each depositor at each deposit taker. No regulation sets a temporary high balance limit. Part 6 of the Act has been in force since 1 July 2025.
- **A deposit in another currency is not protected.** Section 192(1)(a): a protected deposit is a debt security whose "payments of the principal and interest are only in New Zealand currency", or in a currency that the regulations prescribe. They prescribe none.
- **A current and a savings account are protected.** Regulation 5(2)(a) lists the kinds of protected deposit under four headings: "Current accounts and savings accounts", "Term deposit products", "Notice account products" and a positive balance of a revolving credit contract. Every product of PE is of the first (PE roadmap, section 6).
- **Accrued interest counts.** Section 192(3): "The amount of the protected deposit at a particular time is (a) the principal to be repaid under the debt security as at that time; and (b) accrued interest for the debt security as at that time, if any". Section 218 lets the Reserve Bank estimate it when working it out would take too long. So row 30's question has an answer in the Act.
- **The Act says nothing of tax.** The draft guidance has the accrued interest be "the gross interest accrued but not credited to the account", and the estimate of the compensation be "the aggregate balance plus aggregate accrued interest before tax or $100,000, whichever is the lesser". That fits the new core, whose accrued interest is before tax (ADR 0009 point 37).
- **Nothing is set off.** Section 216: "the liabilities (if any) that are owing by the eligible depositor to the licensed deposit taker must be disregarded". The draft guidelines say of the file: "Negative values: Convert to 0", and the draft guidance has interest that the customer owes and interest that the customer is owed "netted per account and only positive interest provided". In the new core an account is below zero only by a reversal (CL7 R16), and accrued interest only by a back-dated posting (PE6 R18).
- **The moment is one that the Reserve Bank names.** The "quantification time" is "the time specified in the notice" by which the Reserve Bank says that a deposit taker has failed (sections 191 and 194), and is no earlier than the failure. It is a time, and not the close of a day. The view is as the books stand when it is read (R6).
- **Nothing names a rounding mode but a draft.** The Act and the regulations have no rule for a fraction of a cent. The draft guidelines say of an amount in the file: "apply bankers rounding and leave up to 2 decimal places". `Primitives` has one mode, half away from zero (ADR 0004 point 23), and PE7 builds no file. R4 says what follows.
- **Who is not eligible is by who the depositor is.** Section 191(1): an eligible depositor is "a holder of a protected deposit or a person on whose behalf a protected deposit is held", but not a licensed deposit taker, a licensed insurer, an operator of a designated FMI, a bank of another country, a government agency, or an associated person or a director of the deposit taker that failed. A company is a person like any other. The customer of the new core has a number, a kind and a name (CL2 R5), and none of these can be read from them.
- **The scheme looks through some accounts, and the bank cannot.** Two or more people who hold a deposit jointly have "an equal share" (section 204). A deposit that a lawyer, an accountant or a real estate agent holds for a client, and a few arrangements more, count as the client's (section 191(2); regulation 7 and schedule 2). The trustees of one trust are one person, apart from themselves (section 209). A first consumer holds its clients' money on an account of its own ([../consumers/mywealth.md](../consumers/mywealth.md), section 1), and the bank does not know whose money it is.
- **Nothing that was read speaks of a dormant account, a frozen account or money on hold.** Part 6 of the Act has neither "dormant" nor "unclaimed". The draft standard has the file say whether the deposit taker "has suspended, in whole or in part, the repayment of the deposit", which is a mark on a deposit that is protected all the same.
- **"Single customer view" is not New Zealand's word.** The draft standard defines a "single depositor view" as "an electronic file containing SDV information", which a deposit taker must "at all times, be able to produce" within 24 hours, from 1 December 2028. It is one line for each depositor and account, with 56 fields, of which one is a figure that is added up: the estimate of the compensation. The roadmap, the map of roadmaps and the glossary say "single customer view", and this spec keeps it for the bank's read.
- **The read of a customer gives no balance** (CL2 R8): each account with its account number, its product code, its currency and its opening date, on a connection of its own. The read of the accounts with their products gives the state and the kept balance, by a page of account ids or by a list of them (PE1 R18; PE2 R10; PE6 R7), and not by customer. The accounts of a customer are found by an index that is there: `IX_Account_CustomerNumber`, on the customer number and the account id (CL2, "Tables"). So R1 needs no script.
- **The accrued interest of many accounts is read by `Core.Interest` alone**, from its interest rows, by the account id, which is their key (PE2, "Tables"). An account with no interest row has accrued nothing.
- **A customer number below `C100001` is one that the core never issues** (CL2 R6): the type takes every text of the letter `C` and six digits, and the core issues from `C100001`. So `C000000` on the route of R10 reads from the first customer.
- **The table of `Core.Interest` has fourteen routes** (PE4 R25). PE5 added its route to the table of `Core.Accounts`.
- **An operator may be told what the view holds**: a name, an account number and a balance (ADR 0007 point 26). The operator frame logs no body (ADR 0007 point 39), and the path of the first route holds a customer number and nothing else of a customer.

## Rules

The words of CL2, CL5, CL7, PE1, PE2, PE6 and PE4 hold here: a customer, the customer number, the customer kind, an account, the account id, the account state, the kept balance, the balance row, a picture, a module transaction, a product, the accrued interest, the interest row, an unrounded amount, rounding, a hold, an account freeze. Words added below.

- **A protection rule** is the one piece of code that knows a deposit protection scheme (R2). **The DCS**, New Zealand's Depositor Compensation Scheme, is the first (R3, R4).
- **The limit** of a rule is the most that the scheme covers for one depositor. Its currency is **the currency of the scheme** (R2).
- **A protected deposit** is an account that the rule says is protected, with what counts of it: its **principal**, which is what counts of its balance, and its **interest**, which is what counts of its accrued interest. Its **amount** is the two added up (R2).
- **A depositor** is whom the scheme covers. In the new core it is a customer (R8).
- **The total** of a customer is the sum of the amounts of its protected deposits. **The cover** is the part of the total within the limit, and **the excess** the part above it (R5).
- **The single customer view** of a customer, or **the view**, is its accounts that are not closed, with what the rule says of each, and its total, its cover and its excess (R5, R6).

### Customers, with their accounts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The customers with their accounts.** The public interface of `Core.Accounts` has a read in two forms, each of which is given a picture of its caller (CL7 R1) and reads in it. **Of one customer**: it is given a customer number, and gives that customer, or none when no customer has the number. **Of a page**: it is given a customer number to read after and a size from 1 to 100, and gives the customers with a higher customer number, in ascending order of the numbers, at most as many as the size. Fewer than the size means that there are no more. Of each customer it gives the customer number, the customer kind and the name, and every account of the customer, in ascending order of the account ids, each with what the read of the accounts with their products gives (PE1 R18; PE2 R10): the account id, the account number, the product code or none, the currency, the opening date, the account state and the kept balance. A closed account is given like any other. A customer with no account has an empty list. The accounts are found by the index of the customer number, and each balance row by its key. The read takes no lock, changes nothing, and is answered whatever the state of the business date. Since it reads in a picture, a customer, its accounts and their balances are of one moment, and so are all the customers of a page. `Core.Accounts` learns nothing of a scheme by it: it gives what it holds, as it does in the read of a customer (CL2 R8). This adds to CL2 R8 and PE1 R18. | ADR 0001 point 20; ADR 0002 point 40; PE roadmap, principle 10; CL2 R8; CL7 R1; PE1 R18; PE2 R10 | Tests |

### The protection rule

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R2 | **A protection rule** is domain code of `Core.Interest` behind one interface, in the namespace `MyBank.Core.Interest.Protection.Domain`. It reads nothing and keeps nothing. It has a word, 1 to 20 characters, each a small letter `a` to `z`, a capital letter or a digit, which only a read names. It answers two questions. **The limit**: a `Money` above zero. Its currency is the currency of the scheme: a rule has one limit, in one currency. **The deposit of an account**: given the currency of an account, its balance, which is a `Money` and may be below zero, and its accrued interest, which is an unrounded amount and may be below zero, it answers **not protected**, with a word of its own that says why, of the form of the rule's own word; or **protected**, with the principal and the interest, each a `Money`. When it turns the accrued interest into money it rounds, through `Primitives`, by a mode that it names (ADR 0004 points 24 and 25). The kernel holds the rule to two things, whatever the rule: a protected deposit is in the currency of the scheme, and neither its principal nor its interest is below zero. A rule that breaks one is a fault, and the read fails. The rule is asked nothing of the customer, of the product or of the state of the account: no scheme that the core knows decides by one of them from what the core holds (R8). No other code of `Core.Interest`, and none of another project, knows the limit of a scheme, the currency that it protects, whether accrued interest counts, how it is rounded, or what a balance below zero counts as: each asks the rule. A core has one protection rule, which is the one that it is composed with (R11). Only the view of R5 asks it. The code that accrues and pays interest, and the tax rule, are given no protection rule and name none. The tests have a second rule, of another form (R13). | PE roadmap, principle 9, and section 7, rows 2 and 30; [../overview.md](../overview.md), section 4.2; ADR 0001 points 14 and 15; ADR 0004 points 5, 24 and 25; PE4 R8 and CL2 R9, as the pattern | Tests |
| R3 | **The DCS: the limit, and which account is protected.** New Zealand's rule has the word `nzDcs`. Its limit is NZD 100,000.00. An account in NZD is protected. An account in any other currency is not protected, with the word `foreignCurrency`. The rule takes every account of the new core as a current or a savings account that is repayable in New Zealand currency, under New Zealand law, at an office in New Zealand: every product of PE is such an account, and the bank has no office elsewhere. So an account under any product, and an account of CL that has no product, is protected when it is in NZD. The rule is not asked for the state of an account, and nothing that was read leaves out an account for it: a dormant account, an account with an account freeze in place, and an account whose money is on hold are protected like any other, by the balance and not by the available balance. The limit is a figure of the rule's code. When the law changes it, the code changes: the view is as the books stand, and has no past to keep. | Deposit Takers Act 2023, sections 192(1) and (2), 202(1) and 203(1) and (2); Deposit Takers Regulations 2025, regulation 5(2); PE roadmap, section 7, row 30, and section 6; CL5 R5 | Tests |
| R4 | **The DCS: what counts of an account.** For a protected account, in this order. (1) The **principal** is the balance when that is above zero, and otherwise zero. (2) The accrued interest is rounded to the minor unit of the currency, **half away from zero** (PE2 R3). (3) The **interest** is that money when it is above zero, and otherwise zero. So the interest is what an interest payment would pay the account now (PE2 R27), and an account's accrued interest below half a minor unit, and one below zero, count as nothing. It is before tax: no tax is worked out from accrued interest (ADR 0009 point 37), and the scheme asks for none to be taken off. Nothing is set off: a balance below zero lowers neither the interest of its own account nor the amount of another account, and neither does accrued interest below zero. The rule names the mode itself. It is the mode of ADR 0004 point 23, because neither the Act nor the regulations name another. The Reserve Bank's draft guidelines name bankers rounding for an amount of the file that a later standard asks for ("What was found while this spec was written"). When that file is built, its amounts are rounded as the rule that is then in force says, by ADR 0004 point 24, and `Primitives` gets the mode. Until then the view shows what the bank's own books would pay. The two differ by one minor unit, for an account whose accrued interest ends in exactly half a minor unit. The table "What counts of an account, by hand" has examples, and the tests hold the code to them. | Deposit Takers Act 2023, sections 192(3) and 216; ADR 0004 points 23, 24 and 29; ADR 0009 point 37; PE roadmap, principles 5 and 6; PE2 R3 and R27 | Tests |

What counts of an account, by hand (R3, R4).

| Currency | Balance | Accrued interest | Protected | Principal | Interest | Amount |
|---|---|---|---|---|---|---|
| NZD | 60,000.00 | 54.00000000 | Yes | 60,000.00 | 54.00 | 60,054.00 |
| NZD | 1,825.00 | 0.18250000 | Yes | 1,825.00 | 0.18 | 1,825.18 |
| NZD | 1,825.00 | 0.36500000 | Yes | 1,825.00 | 0.37 | 1,825.37 |
| NZD | 5.00 | 0.00400000 | Yes | 5.00 | 0.00 | 5.00 |
| NZD | 5.00 | 0.00500000 | Yes | 5.00 | 0.01 | 5.01 |
| NZD | 0.00 | 0.00000000 | Yes | 0.00 | 0.00 | 0.00 |
| NZD | 300.00 | −0.42000000 | Yes | 300.00 | 0.00 | 300.00 |
| NZD | −12.00 | 0.00000000 | Yes | 0.00 | 0.00 | 0.00 |
| NZD | −12.00 | 0.03000000 | Yes | 0.00 | 0.03 | 0.03 |
| USD | 1,000.00 | 0.45000000 | No, `foreignCurrency` | None | None | None |

Bankers rounding would give 0.36 for the accrued interest of 0.36500000, and 0.00 for 0.00500000.

### The view

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **The single customer view of a customer** is a calculation of the domain code. It is given the protection rule, and the accounts of one customer that are not closed, each with its currency, its balance and its accrued interest. It asks the rule for the deposit of each account (R2), and holds the answer to the two things of R2. The **amount** of a protected deposit is its principal plus its interest. The **total** is the sum of the amounts of the customer's protected deposits, a `Money` in the currency of the scheme, which is zero for a customer who has none. The **cover** is the lesser of the total and the limit. The **excess** is the total less the cover. So the cover and the excess add up to the total, and neither is below zero. A closed account is not given to the calculation: it holds no money, takes no posting, and what its accrued interest was is never paid (CL5 R16; ADR 0009 point 29). An account that is not protected is in the view, with the rule's word, and adds nothing to the total. Every figure is a sum of money that was rounded for each account, never the rounding of a sum (ADR 0004 point 29). The kernel knows no number of a scheme: it adds up, and compares with the limit that the rule gives. The table "The single customer view, by hand" has examples, and the tests hold the code to them. | PE roadmap, items, PE7, section 7, row 30, and principles 5, 6 and 9; Deposit Takers Act 2023, section 203(1), as the first rule's law; ADR 0004 point 29; ADR 0001 point 14 | Tests |
| R6 | **Reading the view of one customer.** The public interface of `Core.Interest` has a read that is given a customer number. It is made in one picture (CL7 R1), in these steps. (1) It asks `Core.Accounts` for the customer with its accounts (R1), in the picture. With none it answers **unknown customer**. (2) It reads the interest rows of the customer's accounts that are not closed, by their account ids, in the picture: of each the accrued interest and the business date of the last accrual. An account with no interest row has accrued zero, and has no such date. An account that was taken on with an opening accrued interest has a row from then on, and before its first accrual the date is the day as at ([MG3](mg3-the-load-path-in-the-new-core.md) R22). (3) It makes the view (R5). It answers the word of the protection rule and its limit; the customer number, the customer kind and the name; each account that is not closed, in ascending order of the account ids, with its account number, its product code or none, its currency, its account state, its balance, its accrued interest as an unrounded amount, the business date of its last accrual or none, and what the rule says of it: not protected, with the word, or protected, with the principal, the interest and the amount; the number of its protected deposits; and the total, the cover and the excess. The read takes no lock, changes nothing, records nothing and logs nothing, and is answered whatever the state of the business date. It is **as the books stand**: the balance is the kept balance, as the last posting that committed left it, and the accrued interest is what the closes so far have accrued. The interest of the business date itself is not in it before the close of that date, which is when the bank's books earn a day's interest (ADR 0009 points 1 and 2). While a date is closing, the accounts of one customer may be accrued through different dates, and the date of each says so (PE3 R23). The view keeps nothing: no table and no figure of its own. What it reads is held by the comparison of the subledger with the GL (CL6 R7) and by the comparison of interest (PE2 R30). The view is no entitlement: what a depositor is paid is for the Reserve Bank to work out, as at a time that it names (R8). | PE roadmap, items, PE7, and section 7, row 30; ADR 0002 point 40; ADR 0007 point 30; ADR 0001 point 20; CL7 R1; PE2 R27; PE3 R23 | Tests |
| R7 | **Reading the views of many customers.** A second read of `Core.Interest` is given a customer number to read after. In one picture it asks `Core.Accounts` for the page of the customers after that number (R1), reads the interest rows of all their accounts that are not closed, in lists of 1,000 account ids at most, and makes the view of each customer (R5). It answers the word of the protection rule and its limit; the views, in ascending order of the customer numbers, 100 at most, each with what R6 gives of one customer; and whether there are more, which it knows by asking for one customer more than it gives: when the page is full it asks `Core.Accounts` once more, in the same picture, for one customer after the last of the page (R1 gives 100 at most). A customer with no account, and one whose accounts are all closed, has a view with no account and a total of zero. A customer number that no customer has is read after like any other: the core issues none below `C100001` (CL2 R6), so `C000000` reads from the first. The 100 is written once, in the code of `Core.Interest`. One answer is one picture: its views are of one moment, and a transfer between two of its customers is in both views or in neither. Two answers are two pictures. A run of pages gives each customer once, because a customer is never removed and never changes its number, and it is of one moment only while nothing is posted between its first page and its last: a transfer that is made in between, from a customer of an earlier page to one of a later page, is counted with both. A customer that is opened while a run of pages is read may be in it or not. The read takes no lock, changes nothing, records nothing and logs nothing, and is answered whatever the state of the business date. | PE roadmap, items, PE7, and principle 10; ADR 0002 point 40; ADR 0007 point 30; ADR 0001 point 20; CL2 R5 and R6; PE4 R22, as the pattern | Tests |
| R8 | **Who a depositor is, and what the view is not.** One customer is one depositor, and every customer is taken as eligible, whatever its kind: a company is a depositor as a person is. The core holds nothing that says that a customer is one of those whom the scheme leaves out, and no rule of PE7 adds it. An account is its customer's, in whole: the core has no account of two customers, and does not know for whom a customer holds money. So the view of a corporate customer that holds the money of its clients is one view with one limit. Two customers that are one person have two views, each with the limit: the core cannot tell. The view decides nothing, and nothing in the core decides by it: no posting, no state and no step of EOD reads it. It is not what a depositor would be paid. That is worked out by the Reserve Bank, as at the time that it names, from what the bank gives it and from what it learns elsewhere. The guide says so, and says what an operator has to know of a customer beside the view. | Deposit Takers Act 2023, sections 191(1), 202(2), 204, 209 and 217; PE roadmap, section 7, row 30, and section 6; CL2 R5 and R11; [../consumers/mywealth.md](../consumers/mywealth.md), section 1 | Review; by hand |

The single customer view, by hand (R3 to R7). A local bank with the products of PE1 R25, whose first business date is 2026-11-01. Each account is credited on 2026-11-01 and left alone, but for the last. Nine closes later, on 2026-11-10, each account has nine accruals, and no interest has been paid.

| The customer | The account | Balance | Accrues a day | Accrued interest | Principal | Interest | Amount |
|---|---|---|---|---|---|---|---|
| The first, a person | Under `SNZD` | 60,000.00 | 6.00000000 | 54.00000000 | 60,000.00 | 54.00 | 60,054.00 |
| | Under `SNZD` | 45,000.00 | 4.50000000 | 40.50000000 | 45,000.00 | 40.50 | 45,040.50 |
| The second, a person | Under `SNZD` | 1,825.00 | 0.18250000 | 1.64250000 | 1,825.00 | 1.64 | 1,826.64 |
| | Under `SUSD` | USD 1,000.00 | 0.05000000 | 0.45000000 | Not protected | | |
| The third, an organisation | Under `CNZD` | 250,000.00 | 12.50000000 | 112.50000000 | 250,000.00 | 112.50 | 250,112.50 |
| The fourth, a person | Under `SNZD` | 500.00 | 0.05000000 | 0.45000000 | 500.00 | 0.45 | 500.45 |
| | Under `SNZD` | −12.00 | 0.00000000 | 0.00000000 | 0.00 | 0.00 | 0.00 |
| The fifth, a person | None | | | | | | |

The second account of the fourth customer was credited 12.00 and debited 12.00 on 2026-11-01, and the credit was reversed on 2026-11-10.

| The customer | Protected deposits | Total | Cover | Excess |
|---|---|---|---|---|
| The first | 2 | 105,094.50 | 100,000.00 | 5,094.50 |
| The second | 1 | 1,826.64 | 1,826.64 | 0.00 |
| The third | 1 | 250,112.50 | 100,000.00 | 150,112.50 |
| The fourth | 2 | 500.45 | 500.45 | 0.00 |
| The fifth | 0 | 0.00 | 0.00 | 0.00 |

The fourth customer's total is not 488.45: the 12.00 that the customer owes is not set off. A total of 99,999.99 has a cover of 99,999.99 and no excess, one of 100,000.00 a cover of 100,000.00 and no excess, and one of 100,000.01 a cover of 100,000.00 and an excess of 0.01.

### Locks, and what is logged

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **The locks, and what is logged.** The reads of R1, R6 and R7 take no lock, and a picture waits for no row (CL7 R1). So no posting, no step of EOD and no close waits for a view, and a view waits for none of them. Nothing is logged by `Core.Interest` for a view, and nothing is counted: the operator frame logs the request, with the operator's name and the path, and no body (ADR 0007 point 39). The path of the first route holds a customer number. No log entry, no trace and no metric holds a name, an account number or an amount of a view. | ADR 0002 points 39 and 40; ADR 0007 points 26 and 39; CL7 R1 | Tests |

### The operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R10 | **Two routes.** The table of `Core.Interest` (PE2 R33; PE6 R27; PE4 R25) gets two routes, and then holds sixteen. `GET /operator/core/customers/{customerNumber}/single-customer-view` gives the read of R6. `GET /operator/core/single-customer-views/{afterCustomerNumber}` gives the read of R7. A customer number outside its form is refused with `invalidRequest` before anything is read. Each route does nothing but call its project and write what it answers, as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a no. Both are reads, and change nothing. No route names a limit, a currency or a rule: an operator cannot have a view made by another rule than the one the core is composed with (PE roadmap, principle 13). `docs/operator-routes.md` gets a row and a `curl` request for each, in the commit that adds the route (CH2 R63). This adds to PE4 R25. | ADR 0007 points 3, 7 to 9, 26, 28 to 30, 41, 43 to 46 and 48; PE roadmap, section 7, row 6, and principle 13; PE4 R25 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R11 | **Composing.** Both hosts compose the protection rule that the core has, which is `nzDcs` and no other, with `Core.Interest`; with `Core.Accounts`, the read of R1; and with `Core.Interest`, the reads of R6 and R7. `bank-api` hands the operator frame the table of `Core.Interest` with its sixteen routes. `bank-worker` runs nothing new. The code of `src/` has no second protection rule. Nothing of `Channels`, of `Payments` or of a backend changes, and no route of the outward contract reaches a view. This adds to PE4 R26 and CL1 R27. | ADR 0001 points 5, 7, 8, 23 and 24; PE roadmap, principles 9 and 16; PE4 R26; CL2 R17, as the pattern | Architecture test (SK1 R7); tests |
| R12 | **Configuration.** No setting is added, and none changes. Which protection rule a core has, the limit of the DCS and its rounding mode are code. No health check is added, no schema script, and no step: the step list is the five steps of PE5. | PE roadmap, principles 9 and 14; PE5 R11 | Tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R13 | **The fixture, and a second rule.** `Testing` composes the protection rule `nzDcs`, as the hosts do, unless the test gives another. No check is added to those of CL, PE2, PE6, PE4 and PE5: a view writes nothing, so no row can be wrong by it. The tests of `Core.Interest.Tests` have a second protection rule, of the tests' own, with the word `flat`. Its limit is USD 500.00. An account in USD is protected, and any other is not, with the word `notUsd`. Its principal is the balance when that is above zero, and otherwise zero, and its interest is always zero: under it accrued interest does not count. So a view by `flat` has another currency, another limit and no interest, and nothing but the rule was changed. | ADR 0002 points 27 to 29; ADR 0001 point 46; PE roadmap, principle 9; PE4 R28, as the pattern | Tests |
| R14 | **The views, against a calculation of the tests' own, and what a read costs.** The test of two months from a seed (PE6 R32; PE4 R30) reads, after its last close, the view of every customer, in pages. It holds each to figures that the test works out itself, from the rows that it reads as the module login: the balance of each account as the sum of its posting lines, and its accrued interest as the sum of its accruals and its interest adjustments since its last interest payment or interest write-off. That calculation shares no code with the bank's and none with the protection rule. It also holds the sum of the principals of all the views to the sum of the kept balances above zero of the accounts in NZD that are not closed, and the number of the views to the number of the customers. One figure of time is measured once, when PE7 has landed, and written into row 30 of section 7 of the PE roadmap: how long it takes to read every view, in pages, of a core with 10,000 accounts of 5,000 customers. A read holds up nothing (R9), so the figure says how long an operator waits, and not how long the bank is closed. | PE roadmap, closing demo, step 13, principles 6 and 11, and section 7, row 31; PE6 R32; PE4 R30 | Tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R15 | **The local run.** The AppHost changes nothing. PE7 has no schema script, so a local bank from before it needs no reset: its views are read as soon as the hosts are those of PE7. The chart and the products of the local bank do not change. | PE roadmap, closing demo; PE4 R31; PE5 R23 | By hand |
| R16 | **Documents.** [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the two requests by hand, the table "The single customer view, by hand", and what R8 says: that a view is no entitlement, and what an operator has to know of a customer beside it. `docs/operator-routes.md` gets what R10 says. The closing demo of PE gets its fifteenth step from the two requests (PE roadmap, section 3). The documents in the table at the end of this spec are changed when it says. | PE roadmap, section 7, row 6, and section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **Who is not eligible.** A customer that is another deposit taker, an insurer, a government agency, or a director or an associated person of the bank has a view like any other, with a cover that the scheme would not pay.
- **Whose money it is.** An account that a customer holds for others, on trust or under one of the arrangements that the scheme looks through, is viewed as the customer's own. The scheme would cover each person behind it, each up to the limit, or the trust as one person. A first consumer's client money account is the case that the bank has.
- **One person who is two customers.** Each has a view and a limit. Under the scheme the two are one depositor, with one limit.
- **An account of two customers.** An account has one customer (CL2 R11).
- **The quantification time.** The view is of the moment at which it is read. Nothing gives it for a moment that has passed, and a payment that is on its way through clearing is in it or not as the books stand.
- **The interest of the business date.** An account's accrued interest holds the days that have closed. A view that is read in the afternoon lacks the interest of that day, which the Act would count "as at that time".
- **A run of pages while the bank takes business.** Its views are of different moments (R7). Nothing tells a reader so, and no answer says under which business date it was made.
- **Bankers rounding.** The view rounds the accrued interest of an account as an interest payment does (R4). The file of the Reserve Bank's draft would differ by a cent for an account whose accrued interest ends in exactly half a cent.
- **Interest that a back-dated posting has not yet moved.** An interest adjustment is made in the close of the business date on which the posting was booked (PE6 R14). Until then the accrued interest is as it was.
- **Accrued interest below zero.** It counts as nothing, and is not taken off the balance. The bank debits no account for it either (ADR 0009 point 33).
- **A hold, an account freeze and a dormant state.** Each account counts in full. The view gives the state of an account, and not whether it is frozen or has money on hold.
- **A product that is no current or savings account.** The rule takes every account in NZD as protected. A product that the scheme does not list, such as one that can be traded, would need a rule that is asked for the product.
- **A change of the limit.** The limit is in the code of the rule. Nothing reminds anyone that the law has changed, and no view says which limit held on a past date.
- **A customer with very many accounts.** A view holds every account of its customer that is not closed, and a page holds 100 views, however long each is.
- **A protection rule that is changed under a core.** Nothing is kept, so a core that is composed with another rule gives views by that rule from then on. No core is composed with a second rule but in the tests.
- **What the Reserve Bank's file holds beside the figures.** The view has no contact details, no tax data and no product name. An operator reads the tax data of a customer by its own route (PE4 R14).
- **A standard that is in force.** What this spec says of the file is from a draft of October 2025. The rules R3 and R4 rest on the Act and the regulations.

## Domain types

In the namespace `MyBank.Core.Interest.Protection.Domain`. The reads of R6 and R7 are in `MyBank.Core.Interest.Protection`. The domain types are given values and give values back, and reach no database and no clock (ADR 0001 point 14). They use the public types of the domain code of `Core.Accounts` and of `Primitives` where there is one: the customer number, the customer kind, the account number, the account state, `Money`, `UnroundedAmount`.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The protection rule | The two questions of R2 | R2: an interface. Its word, its limit, and the deposit of an account. |
| The deposit of an account | Not protected, with a word; or protected, with a principal and an interest | R2: the answer of the rule. The amount of a protected one is the two added up. A word is 1 to 20 small letters, capital letters and digits. |
| The DCS | The protection rule `nzDcs` | R3, R4. |
| What counts of an account, under the DCS | A currency, a `Money` and an unrounded amount | R4: for NZD, the balance when it is above zero, and the accrued interest, rounded half away from zero, when that is above zero; for another currency, `foreignCurrency`. |
| An account of a view | An account number, a product code or none, a currency, an account state, a balance, an accrued interest, the date of the last accrual or none, and the deposit | R5, R6: one account that is not closed, with what the rule says of it. |
| The single customer view | A customer number, a kind and a name, the accounts of the view, the number of protected deposits, the total, the cover and the excess | R5: the total is the sum of the amounts, the cover the lesser of the total and the limit, and the excess the rest. It throws for a closed account, and is a fault when the rule gives a protected deposit in another currency than the limit, or an amount below zero. |

The answers of the reads of R6 and R7 are public types of `Core.Interest`. The reads reach the database and are not domain code: each is tested against a database (ADR 0001 point 15).

### In `Core.Accounts`

| Type or calculation | Changes |
|---|---|
| A customer with its accounts | New (R1): the customer number, the kind and the name, and the accounts of the customer, each as the read of the accounts with their products gives one. |

## Routes and wire shapes

PE7 adds no route to the outward contract, and changes nothing under `docs/contracts/`. It adds nothing to a health check.

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes". A date is `yyyy-MM-dd`, and a count is a JSON number. An amount is the object of ADR 0006 point 55, and an unrounded amount that of PE2.

**The single customer view of a customer.**

```
GET /operator/core/customers/C100002/single-customer-view
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "protectionRule": "nzDcs",
  "limit": { "amount": "100000.00", "currency": "NZD" },
  "customerNumber": "C100002",
  "customerKind": "person",
  "customerName": "Aroha Ngata",
  "accounts": [
    {
      "accountNumber": "99-0001-0500023-000",
      "productCode": "SNZD",
      "state": "open",
      "balance": { "amount": "1825.00", "currency": "NZD" },
      "accruedInterest": { "amount": "1.64250000", "currency": "NZD" },
      "accruedThroughDate": "2026-11-09",
      "protected": true,
      "principal": { "amount": "1825.00", "currency": "NZD" },
      "interest": { "amount": "1.64", "currency": "NZD" },
      "protectedAmount": { "amount": "1826.64", "currency": "NZD" }
    },
    {
      "accountNumber": "99-0001-0500031-000",
      "productCode": "SUSD",
      "state": "open",
      "balance": { "amount": "1000.00", "currency": "USD" },
      "accruedInterest": { "amount": "0.45000000", "currency": "USD" },
      "accruedThroughDate": "2026-11-09",
      "protected": false,
      "notProtectedReason": "foreignCurrency"
    }
  ],
  "protectedDeposits": 1,
  "total": { "amount": "1826.64", "currency": "NZD" },
  "cover": { "amount": "1826.64", "currency": "NZD" },
  "excess": { "amount": "0.00", "currency": "NZD" }
}
```

| Field | Holds |
|---|---|
| `protectionRule` | The word of the protection rule that the core is composed with. |
| `limit` | The limit of the rule. Its currency is that of `total`, `cover` and `excess`. |
| `accounts` | A list, which is empty for a customer with no account that is not closed. A closed account is not in it. |
| `productCode` | The product of the account. Left out for an account of CL. |
| `state` | `open` or `dormant`. |
| `balance` | The balance of the account as the books stand, with its sign. It is not the available balance. |
| `accruedInterest` | An unrounded amount, with its sign. Zero for an account that has had no accrual. |
| `accruedThroughDate` | The business date of the account's last accrual. Left out when it has had none. For an account that was taken on with interest and has had none yet, the day as at ([MG3](mg3-the-load-path-in-the-new-core.md) R22). |
| `protected` | Whether the rule says that the account is a protected deposit. |
| `principal`, `interest`, `protectedAmount` | What counts of the balance, what counts of the accrued interest, and the two added up. All three are left out of an account that is not protected. |
| `notProtectedReason` | The word of the rule. Under the DCS it is `foreignCurrency`. Left out of a protected account. |
| `protectedDeposits` | The number of the accounts of the list that are protected. |
| `total` | The sum of every `protectedAmount`. |
| `cover` | The lesser of `total` and `limit`. Under the DCS it is the bank's estimate of what the scheme would cover, and no entitlement. |
| `excess` | `total` less `cover`. |

A customer number that no customer has is answered `200`, `{ "outcome": "unknownCustomer" }`. A customer number outside its form is answered `400`, `invalidRequest`.

**The single customer views of many customers.**

```
GET /operator/core/single-customer-views/C100004
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "protectionRule": "nzDcs",
  "limit": { "amount": "100000.00", "currency": "NZD" },
  "views": [
    {
      "customerNumber": "C100005",
      "customerKind": "person",
      "customerName": "Hemi Walker",
      "accounts": [],
      "protectedDeposits": 0,
      "total": { "amount": "0.00", "currency": "NZD" },
      "cover": { "amount": "0.00", "currency": "NZD" },
      "excess": { "amount": "0.00", "currency": "NZD" }
    }
  ],
  "more": false
}
```

Each view holds what the route of one customer writes from `customerNumber` on. `views` is in ascending order of the customer numbers, and is empty when no customer has a higher number than the one of the path. `more` is `true` when there is a customer after the last of the page: the next request names the `customerNumber` of that last one. `C000000` reads from the first customer. A customer number outside its form is answered `400`, `invalidRequest`.

## Test list

Tests are in these projects.

- `Core.Interest.Tests`: the protection rule and the view, with no database; the two reads, each against a fresh test database; the operator routes, with the table of `Core.Interest` in the operator frame; and the views after two months from a seed.
- `Core.Accounts.Tests`: the customers with their accounts.
- `Testing.Tests`: what the fixture composes. `Hosts.Tests`, `Contract.Tests`: what the hosts compose, and that the contract tests pass as they did. `Architecture.Tests`: by the tests that are there.

Unless a test says otherwise: "a core" is that of PE4's test list; "an account that holds" an amount is an account under `SNZD` of a customer of the test's own, opened on the first business date, 2026-11-01, and credited that amount on that date; and every test that closes a date ends with the checks that such a test ends with since PE5.

### R1 The customers with their accounts

- **Of one customer.** A customer with three accounts, of which one is dormant and one closed: the read gives the customer with its kind and its name, and the three accounts in the order of their ids, each with its account number, its product code, its currency, its opening date, its state and its kept balance. A customer with no account has an empty list. A customer number that no customer has gives none.
- **Of a page.** With five customers: after `C000000` with a size of 2 it gives the first two, after the second the next two, and after the fourth one, which is fewer than the size. After the last it gives none. A size of 0 and one of 101 throw.
- **An account of CL** is given with no product code.
- **One moment.** In a picture that was begun before a transfer between two accounts of one customer committed, the read gives both balances as they were. In one that was begun after it, both as they are.
- The read takes no lock: it is answered while another transaction holds the lock on one of the accounts.

### R2 to R4 The protection rule

Domain code, with no database:

- **The DCS.** Its word is `nzDcs`, and its limit NZD 100,000.00.
- **What counts.** Each row of the table "What counts of an account, by hand" gives its answer. An account in USD, in JPY and in KWD is not protected, `foreignCurrency`, whatever it holds.
- **Half away from zero.** An accrued interest of 0.36500000 counts as 0.37, of 0.00500000 as 0.01, of 0.00499999 as 0.00, and of −0.00500000 as 0.00.
- **The bounds.** With a rule of the test that gives a protected deposit in another currency than its limit, one with a principal below zero and one with an interest below zero: the view is a fault for each.
- **The second rule.** By the rule `flat`: an account in USD that holds 300.00 and has accrued 0.45000000 is protected, with a principal of 300.00 and an interest of zero. An account in NZD is not protected, `notUsd`.
- No type of `MyBank.Core.Interest` outside the namespace `Protection` names the DCS, and none but the rule and its tests holds the number 100,000: read from the assembly and from the sources.

### R5 The view

Domain code, with no database:

- **Each customer of the table** "The single customer view, by hand" has the amounts, the number of protected deposits, the total, the cover and the excess of the table.
- **At the limit.** Totals of 99,999.99, of 100,000.00 and of 100,000.01 have the covers and the excesses that follow the table.
- **No set-off.** A customer with an account of 500.00 and one of −12.00 has a total of 500.00.
- **Nothing protected.** A customer with one account in USD, and one with no account, each have a total, a cover and an excess of NZD 0.00, and no protected deposit.
- **A closed account** that is given to the calculation throws.
- **By the rule `flat`**, a customer with accounts of USD 300.00 and USD 450.00 and one of NZD 60,000.00 has a total of USD 750.00, a cover of USD 500.00 and an excess of USD 250.00.

### R6, R7 The reads

- **The second customer of the table.** After nine closes the read of the customer gives the first example under "Routes and wire shapes".
- **The first and the third customer** read the totals, the covers and the excesses of the table.
- **The fourth customer.** After the reversal of the credit of 12.00 on 2026-11-10, the view has two accounts, the second with a balance of −12.00 and a principal of 0.00, and a total of 500.45.
- **Unknown customer** for a customer number that no customer has.
- **What does not change the view.** After a hold on all the money of an account, after an account freeze for all activity, and after the account is made dormant, the view of the customer has the amounts that it had, and the state `dormant`.
- **A closed account.** A customer with one account that was paid its interest off the cycle, emptied and closed, and one that holds 500.00: the view has one account.
- **An account with no interest row**, under a product that pays no interest, has an accrued interest of zero, no date, and its balance as its amount. So has an account that was opened today.
- **Accrued interest below zero.** An account whose accrued interest a back-dated debit took below zero (PE6 R18) has an interest of 0.00, and its balance counts in full.
- **After an interest payment.** An account that holds 1,825.00, of a customer of the fixture, who is exempt (PE4 R28): after the close of 2026-12-01 it was paid 5.48, for 5.47500000, holds 1,830.48 and has accrued 0.18304800. The view has a principal of 1,830.48, an interest of 0.18 and an amount of 1,830.66.
- **While a date is closing.** With a page of 2 and a customer with three accounts, the accrual step is stopped after its first page: the view gives two accounts that are accrued through the closing date and one through the date before, and is answered.
- **One picture.** A view that is read in a picture which was begun before a transfer between two accounts of the customer committed has the total that it had before.
- **Pages.** With 130 customers, the views after `C000000` are 100, with more, and those after the hundredth are 30, with no more. Read after a customer number that no customer has, between two that there are, the page begins with the next one.
- **A customer with no account, and one whose accounts are all closed,** is in the page, with a total of zero.
- **By another rule.** With the rule `flat`, the second customer of the table has one protected deposit, in USD, of 1,000.00, a cover of USD 500.00 and an excess of USD 500.00: nothing but the rule was changed.
- The reads write nothing: the number of rows of every table of `core` is the same before and after.

### R9 Locks and logs

- A view is answered while a credit of one of the customer's accounts is held open by the test, and gives the balance from before the credit. A close that is begun while a picture of the views is held open by the test goes through.
- No entry of the log that the test collects, and no activity of a trace, holds the name of a customer, an account number or an amount of a view.

### R10 The operator routes

In `Core.Interest.Tests`, with the table of `Core.Interest` in the operator frame:

- Each of the two routes answers as "Routes and wire shapes" says: `found`, with accounts that are protected and that are not, and `unknownCustomer`; `found` with `more` `true` and with `more` `false`, and an empty list after the last customer.
- `400`: `C10001`, `c100001` and `100001` as a customer number, on each route.
- With no good credential each answers `401`.
- The test of the tables (CH2 R61) passes: each route is under `/operator/core/` and has its row in `docs/operator-routes.md`. The table of `Core.Interest` has sixteen routes.
- No route of any table of the new core has a path or a field that names a limit or a protection rule: read from the tables.

### R11, R12 The hosts

In `Hosts.Tests`:

- **End to end, in fast-forward.** A customer is opened with an account under `SNZD` and one under `SUSD`, the first credited 1,825.00 and the second USD 1,000.00, and nine dates are closed. The view of the customer reads the total 1,826.64, with one account that is not protected, and the page after `C000000` holds the customer.
- `bank-api` serves the two routes of R10, and at the contract's address each of the new paths answers `404` with no body.
- `/health` of each host has the checks that it had, in their order, and the step list is the five steps of PE5.

In `Testing.Tests`: a core of the fixture is composed with `nzDcs`, and with the rule that a test gives when it gives one.

In `Contract.Tests`: every contract test passes as it did. In `Architecture.Tests`, by the tests that are there: the code of `Core.Interest` keeps SK4 and CH2 R14 and R15, with the protection rule in it: a call of `Math.Round` in the namespace `Protection` fails, and so does a literal that names a table of `Core.Accounts`.

### R13, R14 The fixture, and two months from a seed

In `Core.Interest.Tests`: the test of R14. Beside the accounts of the seed the core has three that earn nothing and hold money from the first business date on: two in USD, so that the rule `flat` protects something, and one in NZD, which takes its customer above the limit of `nzDcs`. After the last close of the two months, every view of every page is held to the test's own figures, the sum of the principals to the sum of the kept balances above zero of the accounts in NZD that are not closed, and the number of the views to the number of the customers. The same is done once more with the rule `flat`.

### R15, R16

No automated test of their own. Shown by hand, once, on a developer's machine, with no Fineract running:

1. `dotnet run --project src/AppHost -- --reset` starts the bank. The first business date `2026-11-01` is set in fast-forward, and the chart and the five products of the guide are made.
2. The five customers of the table "The single customer view, by hand" are opened, with their accounts, and each account is credited as the table says. The second account of the fourth customer is credited 12.00 and debited 12.00.
3. A close of `2026-11-09` is asked for, which closes nine dates. The credit of 12.00 is reversed.
4. The view of each customer reads the figures of the table: for the first a total of 105,094.50, a cover of 100,000.00 and an excess of 5,094.50; for the second one account that is protected and one that is not, `foreignCurrency`; for the third an excess of 150,112.50; for the fourth a total of 500.45; and for the fifth no account.
5. The views after `C000000` read five, with `more` `false`. The views after `C100005` read none.
6. A hold is placed on all the money of the first customer's first account, the second is frozen for all activity, and the second customer's first account is made dormant. The views read the amounts that they read before.
7. A customer number that no customer has reads `unknownCustomer`, and `C10001` is answered `400`.
8. The log of `bank-worker` and that of `bank-api` have no entry of level `Error`, and neither holds the name of a customer.
9. `git status` shows no new file, and no file of the repository holds a secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/`, under `database/schema/` or under `docs/contracts/`.

1. **The customers with their accounts** (R1). Red, then green.
2. **A protection rule, and the view of a customer** (R2, R5): the interface, the deposit of an account, the bounds, the calculation of the view, and the rule `flat` of the tests (R13). Red, then green.
3. **The DCS** (R3, R4). Red, then green.
4. **Reading the view of one customer, and the views of many** (R6, R7, R9, and R10 for the two routes). The green commit also has `Testing` compose the rule (R13), and both hosts compose the rule `nzDcs`. The program of the route tests composes the two reads: the hosts do from step 5 on. Red, then green.
5. **The hosts compose the views** (R11, R12). The red commit has the tests of `Hosts.Tests`, which fail because nothing in `bank-api` answers the two routes.
6. **The views after two months from a seed** (R14). The tests, which pass when they are written: they add no behaviour, and are held to the rules before them. The figure of time is measured here.
7. **Wiring: how to work** (R15, R16). The guide, and the nine steps shown by hand.

Packages used: none that the projects do not have.

PE7 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "Single customer view", "Protection rule", "Protected deposit" and "Cover". |
| With this spec | [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md) | Section 7, row 30: what this spec proposes. Section 8, and the tracking table. Section 9: the documents that this spec names and the roadmap did not. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | ADR 0001 points 5 and 22: what `Core.Interest` holds from PE7 on, and that the view gets no project. Point 20: the read of the customers with their accounts. ADR 0004 point 24: that the DCS names no rounding mode in a rule that is in force, and that the view rounds half away from zero. |
| When this spec is accepted | [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md), [../roadmaps/README.md](../roadmaps/README.md), [../README.md](../README.md) | Section 7, row 30, as decided. The tracking table. The closing demo, the fifteenth step. The item PE7 in the map. "Current work". |
| Step 1 | [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [pe1-products.md](pe1-products.md) | CL2 R8 and PE1 R18: the read of the customers with their accounts. |
| Step 4 | [../operator-routes.md](../operator-routes.md), [pe4-rwt-and-what-is-reported-to-inland-revenue.md](pe4-rwt-and-what-is-reported-to-inland-revenue.md), [pe2-accrual-and-interest-payment.md](pe2-accrual-and-interest-payment.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | The two routes, with their `curl` requests. PE4 R25 and PE2 R33: the sixteen routes. PE4 R28 and PE2 R36: what the fixture composes. CL1 R27: the protection rule. |
| Step 5 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md), [pe4-rwt-and-what-is-reported-to-inland-revenue.md](pe4-rwt-and-what-is-reported-to-inland-revenue.md) | CL1 R27 and PE4 R26: what both hosts compose. |
| Step 6 | [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md), [pe6-interest-after-a-back-dated-posting.md](pe6-interest-after-a-back-dated-posting.md) | Section 7, row 30: the figure that was measured. PE6 R32: what the test of two months holds since PE7. |
| Step 7 | [../guides/using-the-bank.md](../guides/using-the-bank.md) | What R16 lists. |
| When PE7 lands | [../glossary.md](../glossary.md), [../overview.md](../overview.md) | The rows "DCS", "Customer kind", "Single customer view", "Protection rule", "Protected deposit" and "Cover", as built. Section 4.2: the row of deposit protection, with what is built. |
| When PE7 lands | [../README.md](../README.md), [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md) | "Current work", and the tracking table. |
