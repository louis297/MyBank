---
title: MyBank documentation
status: draft
language: en
created: 2026-12-16
updated: 2026-12-27
related:
  - docs/glossary.md
  - docs/overview.md
  - docs/guides/build-and-test.md
  - docs/guides/local-run.md
  - docs/guides/using-the-bank.md
  - docs/guides/host-configuration.md
  - docs/roadmaps/README.md
  - docs/roadmaps/sk-solution-skeleton.md
  - docs/roadmaps/lg-legacy-bank.md
  - docs/roadmaps/ch-channel-layer.md
  - docs/roadmaps/cl-core-ledger.md
  - docs/roadmaps/pe-products-and-eod.md
  - docs/adr/README.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/adr/0007-operator-routes.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/adr/0009-accrual-interest-payment-and-withholding-tax.md
  - docs/contracts/README.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/ch3-the-statement-feed.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch6-return-of-an-inward-payment-and-recalls.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/ch11-work-that-holds-up-other-work-and-small-corrections.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/pe1-products.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/pe7-the-dcs-single-customer-view.md
---

# MyBank documentation

MyBank is a demo core banking system. This folder is its only formal documentation. It says how the documents are organised, what state each one is in, and what work is open now.

Read in this order: this file → [glossary](glossary.md) → the open roadmap → the spec of the item being built → ADRs only when a spec points to one. [overview.md](overview.md) is background for a first read.

## Current work

- **Stage:** bootstrap is done.
- **Open roadmap:** [PE: Products and EOD](roadmaps/pe-products-and-eod.md), opened on 2026-12-25. [CL: Core ledger](roadmaps/cl-core-ledger.md) closed on 2026-12-25, [CH: Channel layer](roadmaps/ch-channel-layer.md) on 2026-12-24, [LG: Legacy bank](roadmaps/lg-legacy-bank.md) on 2026-12-21, and [SK: Solution skeleton](roadmaps/sk-solution-skeleton.md) on 2026-12-19.
- **Open spec:** [PE7](features/pe7-the-dcs-single-customer-view.md), the DCS single customer view, accepted on 2026-12-27. It is the last item of PE, and optional. [PE5](features/pe5-dormancy-and-other-end-of-day-rules.md), dormancy and other end-of-day rules, has landed.
- **Now:** [PE7](features/pe7-the-dcs-single-customer-view.md) is being built, by its behaviour commits. It decides what the single customer view counts, from the Deposit Takers Act 2023, and where the scheme's rule is kept (PE roadmap, section 7, row 30). PE7 is optional: the user may still have the closing demo of PE shown without it (PE roadmap, sections 3 and 8). [ADR 0009](adr/0009-accrual-interest-payment-and-withholding-tax.md), on accrual, interest payment and withholding tax, was accepted on 2026-12-26, after the user had decided that interest gets an ADR of its own (PE roadmap, section 7, row 3), and is built. The user decided one thing more on that day: a product whose accounts a first consumer uses pays interest, with two entries, the interest and the tax (PE roadmap, section 7, row 27). So MyWealth has to know an entry of the kind `tax` before it is connected to a bank whose backend is the new core ([consumers/mywealth.md](consumers/mywealth.md), section 8). The closing demo of CL was shown on 2026-12-25. Test databases are now restored from a template database, which was built as work of its own (CL roadmap, section 7, row 26). The closing demo of CH was shown on 2026-12-24. The user may declare version `1.0.0` of the outward contract (CH roadmap, section 7, row 27), and has not. [ADR 0008](adr/0008-postings-value-dates-and-balances.md), on postings, value dates and balances, was accepted on 2026-12-24, for the CL3 spec to rely on (CL roadmap, section 7, row 2).
- **Recently landed:** [PE5](features/pe5-dormancy-and-other-end-of-day-rules.md), dormancy and other end-of-day rules: `0029_product_dormancy_period.sql`, with the dormancy period that a product may set, and `0030_account_unused_since.sql`, with the date since which an account is unused, on its balance row; in `Core.Ledger` the last movement date in the read of the lines of every account; in `Core.Accounts` the date itself, which an opening, a use and a change to `open` write, the dormancy date in the read of an account, the operation that makes dormant the accounts that are due on a business date, the read of the changes of state of an account, and the ninth word of the comparison, `unusedSince`; in `Core.Eod` the step `makeDormant`, the fourth of five; one more operator route under `/operator/core/`; the counter `mybank.core.accounts.made_dormant`; and in `Testing` the checks of the date and of what EOD made dormant. `SNZD`, `SUSD` and `TNZD` of the local bank set a dormancy period of 365 days. A local bank from before PE5 is reset. Before it, [PE4](features/pe4-rwt-and-what-is-reported-to-inland-revenue.md), RWT and what is reported to Inland Revenue: `0027_product_tax_gl_account.sql`, with the tax payable of a product, and `0028_tax.sql`, with the tax data of the customers and the withholdings, each written once; in `Core.Ledger` the posting kind `tax`, and the sums of the lines of a GL account that have one kind; in `Core.Accounts` the customer of an account in the reads of many, and the customers of a list; in `Core.Interest`, in the namespace `Tax`, the tax rule, which is an interface, and New Zealand's RWT, the one place that knows a rate of tax or what an IRD number is; the tax data of a customer, which an operator sets from the business date or a later one; the withholding of each interest payment, on the cycle and off it, in the transaction of the payment, with a posting of its own when the tax is above zero; the tax in the reads of the interest payments; and the tax report of 1 to 12 calendar months in one currency, with its lines by account, whose total is held to what the GL was credited with; four more operator routes under `/operator/core/`; the counter `mybank.core.interest.withholdings`; and in `Testing` the check of tax, and customers who are exempt unless a test says otherwise. The corporate products of the local bank pay interest since then. A product that was opened before PE4 names no tax payable, and nothing is ever withheld under it. Before it, [PE6](features/pe6-interest-after-a-back-dated-posting.md), interest after a back-dated posting: `0025_posting_dates_index.sql`, with an index on the postings by booking date and value date, and `0026_interest_adjustments.sql`, with the interest adjustments, their days and the interest write-offs, each written once; in `Core.Ledger` the back-dated lines of a business date and the sums of many accounts by value date, in `Core.Products` the rates of a run of dates, and in `Core.Accounts` the accounts of a list, and no closing of an account on the business date of a back-dated posting to it; in `Core.Interest` what a back-dated posting changes of a day's interest, from the balance as it was and the balance as it is; adjusting a business date, in pages of 100 accounts, with one interest adjustment for each account, its days, and one posting for each page; accrued interest below zero, which is carried, and which an operator can have the bank write off; the reads of the adjustments, of their days and of the write-offs; and the comparison of interest, which counts them; in `Core.Eod` the step `adjustInterest`, after the accrual step and before the proof step; four more operator routes under `/operator/core/`; the counter `mybank.core.interest.adjustments`; in `Testing` the check of interest, which knows the three tables; and in the tests of `Core.Interest` two months of business from a seed, held to a calculation of their own after every close. No accrual, no interest payment and no posting is ever made anew. A back-dated posting that was booked before PE6 changed no interest, and never will. Before it, [PE2](features/pe2-accrual-and-interest-payment.md), accrual and interest payment: `0023_product_interest_gl_accounts.sql`, with the interest expense and the interest payable of a product, which the database keeps in its currency and without a subledger, and `0024_interest.sql`, with the accruals and the interest payments, each written once, and the accrued interest of each account; in `Primitives` the unrounded amount, with eight decimal places, and rounding, which names its mode, and in `Platform` its mapping; the project `Core.Interest`, above `Core.Accounts` and below `Core.Eod`: a day's interest, worked out from the kept balance at the close by the tiers that hold on the date, with one division and one rounding; the accrual of a business date, in pages of 500 accounts, with one posting for each page, which raises interest payable by what the rounded accrued interest of its accounts rises; the interest payment, on the first day of a month, or off the cycle when an operator asks for it; the change of the state of an account, which moved there from `Core.Accounts` and refuses to close an account that has accrued interest that would be paid; the reads of what an account has accrued, of its accruals and of its interest payments; and the comparison of interest payable with what the accounts have accrued; in `Core.Eod` the steps `payInterest` and `accrueInterest`, before the proof step; in `Core.Ledger` the posting kinds `accrual` and `interest`; in `Core.Accounts` a bank posting, which no hold, no account freeze and no dormant state refuses, and a reversal that refuses what is no movement; five more operator routes under `/operator/core/`, and the changed requests that open a product; the counters `mybank.core.interest.accruals` and `mybank.core.interest.payments`; and in `Testing` the check of interest, which works out every figure by itself. A product that was opened before PE2 earns no interest, so a local bank from before it is reset. No tax is withheld yet. Before it, [PE3](features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md), the EOD batch: `0022_eod_steps.sql`, with the record of the steps of each business date, that one began and that it ended, each written once; the project `Core.Eod`, above every other core project and referenced by none of them: the list of steps, in code; a run, which starts the close, works through the steps and finishes it, and which goes on at the first step that has not ended when it stopped, was stopped, or failed; the EOD lock, which lets one `bank-worker` work at a time; catch-up, as one tick that makes a run for each date; the proof step, which proves the books at the end of each close and stops none; the read of a run; the health check `core:eod` in both hosts, which is `degraded` while a date is closing, and the counters `mybank.core.eod.steps` and `mybank.core.eod.step_failures`; in `Core.Ledger` taking the closing date and a posting for a close, which are EOD's alone, and in fast-forward a close request for a date up to 366 days on, with the outcome `tooFarAhead`; in `Core.Accounts` the proof runs in pages; two more operator routes under `/operator/core/`; and in `Testing` a fixture that closes dates by runs, and the check of the runs. Before it, [PE1](features/pe1-products.md), products: `0020_products.sql`, with the products, their rate sets and the tiers, none of which the module login can change or delete, and `0021_account_product.sql`, with the product code of an account, which a foreign key keeps in the currency and under the GL account of its product; the project `Core.Products`, above `Core.Ledger` and below `Core.Accounts`: opening a product, harmless to repeat by what it asks for, and changing its rates from a business date that has not come, harmless to repeat by a request id; which rate set holds on a date, with the rates of a date that has come never changed; the tiers, which split a balance into parts; the day count actual/365, as two whole numbers for a date; the reads of a product, of every product, and of the rates on a business date; in `Core.Accounts` the opening of an account under a product, which gives it its currency and its GL account, the product of an account in its reads, and the accounts with their products in pages; five operator routes under `/operator/core/`, and the changed request that opens an account; and in `Testing` the products of a test, with the check of the products that stands beside those of the books. No interest is computed yet. Before it, [CL6](features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md), the subledger against the GL and the trial balance: `0019_proof_runs.sql`, with one table that is written once; in `Core.Ledger` the trial balance, for each ledger currency by itself, as the books stand and as they stood at the close of a business date, and the lines of every account added up; in `Core.Accounts` the comparison of the subledger with the GL, which sets the sum of the kept balances under each GL account against its balance from the posting lines, and names each account whose balance row is not what its records say, by one of eight words; proving the books, which makes both at one moment and records whether they agree, harmless to repeat by a request id, with an entry of level `Error` when they differ and the counter `mybank.core.proof_runs`; the health check `core:books` in both hosts, which is `degraded` while the last proof run says that the books differ, and holds nothing up; four more operator routes under `/operator/core/`; in `Testing` the dates of the chart in the check of the ledger; and in the tests of `Core.Accounts` thousands of requests drawn from a seed, after which the books are proved. Before it, [CL5](features/cl5-holds-account-freezes-and-account-states.md), holds, account freezes and account states: `0018_holds_freezes_and_states.sql`, with five tables that are written once, for holds, their releases, account freezes, their liftings and changes of state, and with what is on hold, the state and the account freeze in place on the balance row; in `Core.Accounts` placing and releasing a hold, placing and lifting an account freeze, and changing the state of an account, each under the lock on the account, and each harmless to repeat, by a request id or by what it asks for; the available balance, which is the balance less the amount on hold; the reasons `accountClosed`, `accountFrozen` and `accountDormant` on a posting, and `accountClosed` on a reversal; the read of an account as it is now, and of its holds; six more operator routes under `/operator/core/`; and in `Testing` the rules of all of these in the check of the subledger. Before it, [CL4](features/cl4-back-dated-postings-and-the-balance-on-any-date.md), back-dated postings and the balance on any date: a value date that the caller gives on a credit, a debit, a transfer and a GL posting, never after the business date, never before the first business date, never before the opening date of an account that the posting names, and part of what makes a repeat the same; in `Core.Ledger` the sums of one account up to a value date, and in `Core.Accounts` the balance of an account on a value date, each as the books stand and as they stood at the close of a business date; two more operator routes under `/operator/core/`, and the field `valueDate` of the routes that post; and in `Testing` the rules of a value date in the checks of the ledger and of the subledger. Before it, [CL7](features/cl7-postings-to-an-account.md), postings to an account: in `Platform` a picture, which is a read of one moment over the tables of more than one project; `0017_kept_balances.sql`, with one row for each account that holds its kept balance and its last line number, which the module login can update and cannot delete; in `Core.Accounts` a credit, a debit and a transfer, each one posting in one transaction with the balances that it moves, under a lock on each account, refused with a reason of the bank's business or of bookkeeping, and harmless to repeat by its posting reference; the one use case that reverses a posting, whether or not it names an account, which the ledger's route of a reversal gave way to; the reads of an account with its balance, and of its lines after a line number with the balance of the same moment; five operator routes, one of them moved from the ledger; and in `Testing` an account that holds money, and the check that each account's balance is the sum of its lines and that the accounts under a GL account add up to it. Before it, [CL2](features/cl2-customers-and-accounts.md), customers and accounts: `0015_gl_account_number_key.sql` and `0016_customers_and_accounts.sql`, with the customers and the accounts, none of which the module login can change or delete, and the counts of the numbers that the core issues; the first code of `Core.Accounts`: opening a customer and opening an account, each harmless to repeat by a request id, and each with a number that the core issues; the account number rule, which alone knows the form of an account number, with New Zealand's as the first; the reads of a customer with its accounts and of an account; four more operator routes under `/operator/core/`; and in `Testing` the customers and the accounts of a test. Before it, [CL3](features/cl3-the-gl-and-the-posting-engine.md), the GL and the posting engine: in `Platform` a use case that is run once more when it lost a unique key, and a field of an operator's request that is a list; `0014_chart_and_postings.sql`, with the ledger currencies, the GL accounts, the postings and the posting lines, none of which the module login can change or delete; in `Core.Ledger` the chart, which an operator makes, and the one posting engine, which records a posting whole or not at all, refuses one that breaks a rule of bookkeeping with its reason, answers a repeat from the posting that exists, and reverses a posting once; the reads of a posting, and of the balance of a GL account as the books stand and as they stood at the close of a business date; eight more operator routes under `/operator/core/`; and in `Testing` the ledger currencies of a test database, and the check of the ledger that each test that posts ends with. Before it, [CL1](features/cl1-business-date-and-clock.md), business date and clock: `BankTimeZone` in `Primitives`; in `Platform` an application lock in shared mode as well as exclusive, the module transaction, and how scheduled work waits for its host and stops with it; `0013_business_date.sql`, the first schema script of the new core, with the first business date and its calendar mode, the history of the business date, which nothing updates or deletes, and the close requests; the first code of `Core.Ledger`: the step that sets the first business date, the business date lock, taking the business date, the rule for when a date is due, a close with no steps yet, and EOD in `bank-worker`, which closes each date that is due, or that an operator asked for in fast-forward; the health check `core:business-date` in both hosts, and the gauges of `bank-worker`; the first four operator routes under `/operator/core/`; the settings `Bank:TimeZone`, which has no default, `Core:Eod:StartTime` and `Core:Eod:Interval`; and in `Testing` the first business date of a test database, and the check that its history is whole. Before it, [CH11](features/ch11-work-that-holds-up-other-work-and-small-corrections.md), work that holds up other work, and small corrections: intake, whose tick asks for a run for each feed and waits for none, with the limit of the runs held across ticks, and passes over a feed whose run has not ended; completion and clearing, which take up waiting work in rounds, a hundred at a tick, each from the place where the tick before it ended; an amount of at most 21 characters; a path that is decoded once and matched whole, and a method that is compared exactly, in both frames; the write that ends a return debit, which names the state that it changes from; an alert that each worker tells once, whoever stopped the feed or met the jump; and in the tests the stand-in that gives no response for one account, and requests that are sent byte for byte. Before it, [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md), what a backend refuses, and what an operator can see and put right: the five reasons of a refusal on the backend port, and the rules R70 to R72 of LG6 that the Fineract adapter tells them by; the rejection reasons `AC04`, `AC06`, `AC01` and `AM03`, and the recall outcome `refused`; `0011_refused_bookings.sql`, with a credit of clearing that ends as refused, and what the backend last said of a booking that waits; `0012_withdrawals_and_business_dates.sql`, with withdrawn feeds, ended uses of an account, accepted business dates and their jumps, and one entry for a booking reference in each feed; the eight operator routes that read the feeds, the corporate customers, the waiting work, the refused credits and one inward payment, withdraw a feed that never agreed, end a use of an account, and confirm a business date; intake, which ends no date while the backend's business date has jumped, with the setting `Channels:Intake:BusinessDateJumpLimit` and the field `heldBusinessDate` of `channels:feeds`; and in `Contract.Tests` the landed description `openapi.landed.yaml`, with the check that finds what would break a client. Before it, [CH8](features/ch8-the-end-of-day-statement-as-camt-053.md), the end-of-day statement as camt.053: `GET /v1/accounts/{accountNumber}/statements/{statementDate}`, which gives one `camt.053.001.08` document for one account and one business date, from the channel store alone and never changed; `0010_statement_days.sql`, with `channels.StatementDay`, which nothing updates or deletes, the feed's next statement date, and the business date that a check keeps; intake, which asks the backend for its business date before it reads, and at a check that agrees ends every date before it; the error kinds `unknownStatement` and `statementNotReady`, and `feedStopped` for a statement that is not made; the frame, which can give a document; and in the tests ISO's schema of the message, checks that hold every statement to it and to the element list, and the reference consumer that holds each statement to the feed. Before it, [CH7](features/ch7-credentials-and-what-the-bank-reports.md), credentials, and what the bank reports: `0009_credentials.sql`, with `channels.Credential`, which holds the hash of a secret and never the secret, at most two live for one corporate customer, and none ever removed; the three operator routes that issue a credential and give its secret once, read which there are, and withdraw one for good; the credential check, which reads the store for every request, refuses a withdrawn credential from the next request on, and names the corporate customer and the credential in the trace; the end of the stand-in credentials, of the setting `Channels:StandInCredentials` and of the local run's; `channels:backend`, which says when the backend last answered and since when it has not, with two gauges; the four fields of `channels:feeds`, and two gauges for each feed; the check `payments:waiting`, with the setting `Payments:Waiting:Limit`, which shows the work that waits too long for the backend; and in `Contract.Tests` the bank under test that issues its credentials, and the reference consumer that can be given another secret. Before it, [CH6](features/ch6-return-of-an-inward-payment-and-recalls.md), return of an inward payment, and recalls: `POST /v1/accounts/{accountNumber}/return-instructions`, which sends an inward payment back to its payer, in whole and once, and shares its instruction ids with payment instructions; `0008_inward_payment_returns.sql`, with return instructions beside payment instructions, recalls, and return debits, one of which at most is at work on an inward payment or has sent it back; the rejection reasons `AG09` and `FF12`; the operator route that recalls an inward payment and tells the outcome in its answer; completion, which takes up a recall too; the return reasons `MS02` and `FOCR`, which the bank gives itself; and in `Contract.Tests` the reference consumer that sends return instructions and knows an inward payment that went back. Before it, [CH5](features/ch5-simulated-clearing.md), simulated clearing: `0006_simulated_clearing.sql`, with inward payments, returned outward payments, settlement windows, and a booking that is a credit of clearing; the operator routes of `Payments`, which inject an inward payment, say that an outward payment comes back, and ask for and read a settlement window; clearing in `bank-worker`, which carries each window out under a lock, with the setting `Payments:Clearing:Interval`; the payment states `sent` and `returned`; `0007_entry_return_reason.sql`, and intake, which gives the credit of a payment that came back its return of and its return reason; the feed, which writes the return reason; the operator frame's answer "request id reused"; and in `Contract.Tests` the reference consumer that knows the two sorts of entry. Before it, [CH4](features/ch4-payment-instructions.md), payment instructions: `POST /v1/accounts/{accountNumber}/payment-instructions`, which gives each instruction one answer for good, `accepted` or `rejected`; `0004_payment_instructions.sql`, with what was received, its state and its answer; the module `Payments`, which records an instruction before anything else, brings it to its answer under a lock, and says what it knows of a booking; completion in `bank-worker`, with the setting `Payments:Completion:Interval`; the booking side of the backend port, `IBackendBooking`, and a booking reference on a movement; the Fineract adapter's writes, each after a look by external id, and the stand-in that takes them; `0005_entry_payment_details.sql`, and intake, which copies the instruction id, the counterparty and the reference onto the entry of a booking; the frame, which reads the body of a request; in `Contract.Tests` the reference consumer that sends instructions; the rule R69 of LG6; and the legacy-bank checks that write, which run only when `MYBANK_TEST_FINERACT_WRITES` holds `yes`. Before it, [CH3](features/ch3-the-statement-feed.md), the statement feed: `0003_corporate_customers.sql`, with `channels.CorporateCustomer`, `channels.CorporateCustomerAccount` and the time of a feed's last check that agreed; the two operator routes that make a corporate customer and give it an account, for good; the frame, which tells a route whose credential asked, reads its query and refuses a parameter it does not have, and writes the error it gives back; the cursor, a place in one feed as text that only the bank reads; `GET /v1/accounts/{accountNumber}/entries`, which serves a page from the channel store alone, never above the serving limit, says `unknownAccount` without saying why, and `feedStopped` at the end of a stopped feed; and in `Contract.Tests` the check of every result's body, the reference consumer, the bank under test with both hosts, the test backend with its implementation for Fineract, and the run against a bank that is already running, with `MYBANK_TEST_BANK`, `MYBANK_TEST_BANK_CREDENTIAL` and `MYBANK_TEST_BANK_ACCOUNTS`. Before it, [CH9](features/ch9-the-fineract-adapter-reading.md), the Fineract adapter's reading side: `Backends.Fineract`, which reads an account's journal page by page, gives each entry as a movement or an undoing with a source reference of its own, keeps its position as a place and an id, and gives a balance only when it and the journal are one picture; the check that Fineract's name stays in the adapter; the settings `Backend:Name` and `Fineract:*` of both hosts; the backend watch, the health check `channels:backend` with the business date, and the gauge `mybank.channels.backend.business_date`; the Fineract stand-in, held to canned responses of a real Fineract; the legacy-bank checks, which only read and run only when `MYBANK_TEST_FINERACT` and `MYBANK_TEST_FINERACT_PASSWORD` are set; and the AppHost's argument `--fineract`. Before it, [CH2](features/ch2-the-channel-store-the-backend-port-and-intake.md), the channel store, the backend port and intake: `Currency`, `Money` and `BusinessDate` in `Primitives`; `Platform`, with how a module makes its `DbContext`, the mapping of a currency, an amount, a business date and an instant, the running again of a use case that lost a lock, and the operator frame; the first schema script, `0002_channel_store.sql`, with `channels.Feed`, `channels.StatementEntry` and `channels.BackendBalanceCheck`, and the checks of text columns, of each model against the database, of who names a table and of who changes the schema; the reading side of the backend port; starting a feed; intake in `bank-worker`, page by page, with each piece of activity once, the undoing, the stop at an item that cannot be taken in, the backend balance check, the serving limit and the alert; the health status `degraded` and the check `channels:feeds`; the operator listener of `bank-api`, operator credentials, the first operator route `POST /operator/channels/feeds`, and [operator-routes.md](operator-routes.md). Before it, [CH1](features/ch1-the-frame-of-the-outward-contract.md), the frame of the outward contract: `docs/contracts/` with the contract description at `0.1.0`, its changelog and the examples of the nine error kinds; `Contract.Tests`, whose checks keep the contract's files and whose contract tests call `bank-api` over HTTP and pass every response through one check; the frame in `Channels`, which checks the stand-in credential first, answers a path that is no route with `unknownRoute`, turns a fault into `internalError`, and writes `MyBank-Contract-Version` and `Cache-Control: no-store` on every response under `/v1/`; `bank-api` composing `Channels`; and the local run's credential `local`. Before it, [LG6](features/lg6-verifying-fineracts-behaviour.md), verifying Fineract's behaviour: the rules of what Fineract 1.16.1 does, each kept by a behaviour check, a live check that writes and runs only when `MYBANK_LEGACY_TEST_FINERACT_WRITES` holds `yes`, on customers and accounts it opens for itself; the observations seen by hand, with the reason no check makes them again; the rules for whoever writes to Fineract or reads from it; and the amendments of ADR 0003, ADR 0004 and ADR 0005 that say what was verified. Before it, [LG5](features/lg5-control-reports.md), control reports: the verb `report`, which reads a quiet Fineract through its API and writes the control report as at the business date Fineract closed last, in a fixed form: the counts of customers, accounts and transactions, the two lines of numbers, the sums by currency, the balances, the amounts on hold and the interest not yet posted with the dates it is as at, the trial balance from Fineract's report `Trial Balance Table`, and four checks for each currency; and the live checks, one of which holds the SHA-256 of the baseline's report. Two rebuilds give the same report, byte for byte. Before it, [LG4](features/lg4-advancing-the-business-date.md), advancing the business date: every job of Fineract switched off and the first business date set, with the verb `open`; the advance, which posts the interest that is due on the first day of a month, runs the job `ACC_RBAL` and waits for it, and moves Fineract's business date on by one day, with the verb `advance <business date>`; the stretch of 35 business dates and the verb `rebuild`, which builds the baseline from nothing; and the live checks. Before it, [LG3](features/lg3-the-generator.md), the generator: the default bank written once in `Tooling` (the seed 1, the first business date 2026-11-01, 100 ordinary customers and the three corporate ones), the draw by SHA-256 that is its only source of numbers, the plan of each business date with its customer numbers, account numbers and generator references, the verb `plan` that writes it without Fineract, the verb `book` that carries out the plan of Fineract's business date and books nothing twice, and the live checks. Before it, [LG2](features/lg2-reference-data.md), reference data: the legacy bank's reference data written once in `Tooling` (two currencies, sixteen GL accounts, withholding tax, four products with cash accounting, and the settings the bank relies on), the verb `load` that puts it into Fineract and changes nothing on a second run, the account number `AccountNumber`, and the live checks. Before it, [LG1](features/lg1-fineract-running-locally.md), Fineract running locally: the legacy tooling's solution under `legacy/`, the compose file of Fineract 1.16.1 and PostgreSQL 18.3, the local password store, the client of Fineract's API, the command with `start`, `stop`, `remove`, `backup` and `restore`, and the live checks. Before it, [SK4](features/sk4-code-checks-of-the-architecture-test.md), the architecture test's checks on code: what domain code may name, no read of the operating system's clock, no function of the database server's clock in a literal, and no conversion of a decimal to binary floating point and no rounding outside `Primitives`. Before it, [SK3](features/sk3-hosts-and-the-local-run.md), the start-up check, `ServiceDefaults` with the health checks and telemetry, the hosts `bank-api` and `bank-worker`, and the AppHost that starts the bank locally; [SK2](features/sk2-schema-applicator-and-test-database.md), the schema applicator, the schema journal and the first schema script, `Testing` and the test server, and the script tests; and [SK1](features/sk1-solution-and-reference-checks.md), the solution, the module projects, the architecture test's checks on project files, and CI.

This section is updated in the same change that opens or closes a roadmap, accepts a spec, or lands one.

## Layout

```
docs/
├── README.md        this file: conventions and current work
├── glossary.md      the terms every other document uses
├── overview.md      what the system is, its scope, the directions already settled
├── operator-routes.md  every operator route the bank serves (created with the first one, by CH2)
├── guides/          how to build, test, run and use the bank
├── adr/             decisions that hold across roadmaps
├── roadmaps/        the plan of work, one roadmap open at a time
├── features/        one spec per roadmap item
├── contracts/       the outward contract: API descriptions and example payloads
└── consumers/       what each outside system needs from the bank
```

| Folder | Holds | File name | Status it normally has |
|---|---|---|---|
| `guides/` | How to work with what is built: one file per task | `<task>.md`, for example `local-run.md` | `note` |
| `adr/` | One decision per file, plus `README.md` as the index | `NNNN-short-title.md`, numbered in order of writing | `draft` → `review` → `accepted` |
| `roadmaps/` | One file per roadmap, plus `README.md` as the map of all roadmaps | `<prefix>-short-title.md`, for example `lg-legacy-bank.md` | `note` |
| `features/` | One spec per roadmap item | `<item id>-short-title.md`, for example `lg1-fineract-running-locally.md` | `draft` → `review` → `accepted` |
| `contracts/` | The machine-readable contract and its examples | Fixed by [ADR 0006](adr/0006-form-of-the-outward-contract.md) | Versioned by the contract's own version, not by `status` |
| `consumers/` | One file per outside system | `<system>.md` | `note` |

A folder is created when its first file lands. A new top-level folder under `docs/` needs a row in this table in the same change.

`contracts/` holds the frame of the contract, which CH1 brought. Each later item of the CH roadmap adds its routes to it.

## Front matter

Every Markdown file under `docs/` starts with this block:

```yaml
---
title: Clock and business date
status: draft
language: en
created: 2026-12-16
updated: 2026-12-16
related:
  - docs/glossary.md
  - docs/adr/0001-modules-and-hosts.md
---
```

| Field | Rule |
|---|---|
| `title` | The same text as the first heading. |
| `status` | One of the four values below. |
| `language` | Always `en`. |
| `created` | The date the file was first committed, `yyyy-MM-dd`. Never changes. |
| `updated` | The date of the last change to the meaning of the document. A typo fix does not move it. |
| `related` | Paths from the repository root to the documents this one depends on or changes. May be empty. |

## Status

| Status | Meaning | Build contract? |
|---|---|---|
| `note` | Background, a map, an input, or an idea. Roadmaps and consumer documents are notes. | No |
| `draft` | Being written. May change in any way. | No |
| `review` | The author thinks it is complete. Waiting for the user to read it. | No |
| `accepted` | Agreed. Code is built from it, and code that disagrees with it is wrong. | Yes |

- Only the user moves a document to `accepted`.
- "Landed" is not a status. A spec is landed when all of its behaviour commits are in and its tests pass. That is recorded in the roadmap's tracking table and under "Current work" above.
- An `accepted` spec that turns out to be wrong is corrected in the same change as the code, and the user is told.
- An `accepted` ADR is not rewritten. A change is added under its "Amendments" heading with a date. Until the SK roadmap closed, on 2026-12-19, the project was young, and an ADR was changed in its own text whether it was `accepted` or not. Amendments begin from that date.

## Kinds of document

### Roadmap

A roadmap is one piece of work that ends in a demonstration. Only one is open at a time. It is written when it opens, not before: its items depend on what the previous roadmap taught. The map of all roadmaps, their order and their closing demos is [roadmaps/README.md](roadmaps/README.md).

Sections, in this order:

1. **Assessment**: is this one piece of work, and are its prerequisites in place?
2. **Starting point**: what exists today.
3. **Goal**: what will exist at the end, and the closing demo that proves it.
4. **Principles**: the few rules that shape every item.
5. **Items**: each with a prefix id (`LG1`, `LG2`). One item becomes one spec.
6. **Not doing**: what is left out on purpose, and where it goes instead.
7. **Decisions and questions**: what was decided while writing, and what is still open.
8. **Order and tracking**: the order of the items and a table of their state (not started, spec draft, spec accepted, landed).
9. **Documents each item will change**: existing ADRs, specs, contracts and glossary entries.

A roadmap is closed when its closing demo has been shown. Without the demo it is not closed.

### Spec

A spec describes one roadmap item fully enough to build it test-first. It lives in `features/`.

Sections, in this order:

1. **Summary**: what the item adds, in a few lines.
2. **Rules**: a table with one rule per row. Each rule has an id (`R1`, `R2`) that never changes and is never reused.
3. **Domain types**: the types and the invariants they keep.
4. **Tables**: the schema this item adds or changes.
5. **Routes and wire shapes**: only for items that touch an API. The contract itself is in `contracts/`; the spec points to it. An operator route is described here in full: the spec is its description (ADR 0007 point 46).
6. **Test list**: the tests to write, grouped by rule.
7. **Behaviour commits**: the ordered list of behaviours. Each becomes a red commit and a green commit.

Sections that do not apply are left out, not left empty.

### ADR

An ADR settles a direction or a rule that more than one roadmap relies on. It does not define tables, columns or routes; those are fixed in specs.

Sections: **Context**, **Decision** (numbered points, so other documents can cite them), **Consequences**, **Alternatives considered**, **Amendments**.

The index and the list of ADRs still to be written are in [adr/README.md](adr/README.md).

### Contract

`contracts/` holds the outward contract of the channel layer: the API description and example requests and responses. It is the source of truth for routes and wire shapes. A change to a route or a wire shape starts there, with its version and its contract tests, before any handler changes. The file layout and the versioning rules are set by [ADR 0006](adr/0006-form-of-the-outward-contract.md).

### Consumer document

A consumer document records what one outside system needs from the bank and how it behaves as a client. It is an input to roadmaps, not a design: the bank may choose different routes and field names, as long as the behaviour the document lists is met. It names the version of the other system it was written from (a commit id) and is updated when that system changes. Once a consumer is connected, its document also names the major version of the outward contract it uses (ADR 0006 point 21).

The only one so far is [consumers/mywealth.md](consumers/mywealth.md).

### Guide

A guide says how to build, test, run or use what is built now. It is changed in the same change as the behaviour it describes. The guides are [build-and-test.md](guides/build-and-test.md), [local-run.md](guides/local-run.md), [using-the-bank.md](guides/using-the-bank.md) and [host-configuration.md](guides/host-configuration.md).

The root `README.md` is the short introduction that GitHub shows: what the bank is, how to start it, and where to read on. Details do not go there. Documents written before 2026-12-24 say that the root `README.md` holds such details, for example the ports of the local run or a request by hand: read the guides in its place.

### Glossary

[glossary.md](glossary.md) has one row per term: the term, what it means, and what it is **not**. The last column matters: banking has many words that are easy to confuse (balance and available balance, posting and statement entry).

## Writing rules

- Everything is in English.
- Use the glossary's terms. When no term fits, add one to the glossary in the same change.
- Do not use the word "phase". Work is divided into roadmaps and items.
- Cite a rule as `<item id> R<n>` (`CH3 R4`), an ADR point as `ADR <number> point <n>` (`ADR 0003 point 2`).
- Link to other documents with relative links. Do not link or refer to anything outside the repository's tracked files: other clones do not have it.
- Dates are `yyyy-MM-dd`.
- A document states what is true now. The history of how it got there belongs in git, or in an ADR's "Alternatives considered".
- Say what is decided and what is only proposed. A suggestion is marked as one.

## Working with outside systems

The bank's corporate customers are other systems, built and run elsewhere. The first one expected is MyWealth. These rules keep the bank independent of all of them.

1. **The bank owns the contract.** A contract change lands in this repository first, with a version, and stays backward compatible within a major version. A consumer adapts afterwards, in its own repository.
2. **No shared code.** This repository references no consumer's code, types or tables and publishes no library for them. A consumer that wants fixed responses for its own tests copies the examples from `contracts/` and notes the contract version.
3. **The bank is built and tested alone.** No build, test or demo in this repository needs a consumer to be running. A run with a real consumer end to end is manual, belongs to no one's CI, and is the consumer's work to set up.
4. **Systems connect by explicit configuration**: a base URL and a credential. They are not placed in one AppHost and do not find each other by service discovery.
5. **The bank issues the credentials**, one per corporate customer. They are configuration on both sides and never enter git.
6. **The business date is not fast-forwarded while a real consumer is connected.** Fast-forward is for the bank's own tests and local runs.
7. **A consumer's needs are written down, not assumed.** They go into `consumers/<system>.md`, with the commit of the consumer they were read from. Work in this repository never changes a consumer's repository.

## Changing these conventions

A change to this file is a docs change like any other: one commit, and the user accepts it. When a convention changes, existing documents are brought into line in the same change or listed here as exceptions.
