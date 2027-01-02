---
title: Operator routes
status: note
language: en
created: 2026-12-22
updated: 2027-01-03
related:
  - docs/adr/0007-operator-routes.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch3-the-statement-feed.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch6-return-of-an-inward-payment-and-recalls.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/pe1-products.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/pe7-the-dcs-single-customer-view.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/co2-the-change-of-backend.md
---

# Operator routes

Every operator route that the bank serves (ADR 0007 point 48). An operator route is served by `bank-api` at its operator listener, never at the address of the outward contract, and needs an operator credential. The spec of each route is its description. A test keeps this table whole: every route of every module's table has a row, and no row is without a route.

| Method | Path | What it does | Spec |
|---|---|---|---|
| `POST` | `/operator/channels/feeds` | Starts a feed for an account, in its currency. A repeat is harmless: it answers `alreadyStarted`. | [CH2](features/ch2-the-channel-store-the-backend-port-and-intake.md) R62 |
| `POST` | `/operator/channels/corporate-customers` | Makes a corporate customer, under the id that the operator gives. A repeat is harmless: it answers `alreadyThere`. | [CH3](features/ch3-the-statement-feed.md) R12 |
| `POST` | `/operator/channels/corporate-customers/{corporateCustomerId}/accounts` | Gives an account that has a feed to a corporate customer, until an operator ends that. A repeat is harmless: it answers `alreadyGiven`. | [CH3](features/ch3-the-statement-feed.md) R12 |
| `POST` | `/operator/channels/corporate-customers/{corporateCustomerId}/withdrawn-accounts` | Ends a corporate customer's use of an account, from its next request on. The account may then be given again, to the same one or to another. A repeat with the same request id is harmless: it answers `withdrawn`. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R28 |
| `POST` | `/operator/channels/corporate-customers/{corporateCustomerId}/credentials` | Issues a credential to a corporate customer, and gives its secret, once. A corporate customer has two live credentials at most. A repeat with the same request id is harmless: it answers `alreadyIssued`, with the credential id and no secret. | [CH7](features/ch7-credentials-and-what-the-bank-reports.md) R15 |
| `GET` | `/operator/channels/corporate-customers/{corporateCustomerId}/credentials` | Reads the credentials of a corporate customer: who issued and withdrew each, and when. It gives no secret. | [CH7](features/ch7-credentials-and-what-the-bank-reports.md) R19 |
| `POST` | `/operator/channels/withdrawn-credentials` | Withdraws a credential, for good. The next request that presents it is refused. A repeat is harmless: it answers `alreadyWithdrawn`. | [CH7](features/ch7-credentials-and-what-the-bank-reports.md) R17 |
| `POST` | `/operator/channels/withdrawn-feeds` | Withdraws the feed of an account, when it was started wrongly: only one that has never agreed with the backend. The account may then get a new feed, in any currency. A repeat with the same request id is harmless: it answers `withdrawn`. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R25 |
| `POST` | `/operator/channels/confirmed-business-dates` | Confirms the business date at which the bank is held, because the backend's date jumped. From the next tick on, dates end by it, for good. A repeat is harmless: it answers `alreadyAccepted`. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R34 |
| `GET` | `/operator/channels/feeds` | Reads every feed, live and withdrawn: how far it is, whether it is stopped and why, to whom its account is given, which backend it is in, and when it was carried over from another. With them comes the latest business date that the bank took as right, and the one at which it is held. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R18 |
| `GET` | `/operator/channels/corporate-customers` | Reads every corporate customer, with the accounts that it may use. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R19 |
| `POST` | `/operator/channels/carry-overs` | Carries every feed that is in the one backend over to the other, which is the backend that `bank-api` runs on. All of them or none: with anything in the way it is `refused`, with every reason. A repeat is harmless: it answers `alreadyCarriedOver`. | [CO2](features/co2-the-change-of-backend.md) R11 |
| `GET` | `/operator/channels/carry-overs/{fromBackend}/{toBackend}` | Says what stands in the way of the feeds that are in the one backend going on in the other: for the bank, and for each feed. It changes nothing. | [CO2](features/co2-the-change-of-backend.md) R13 |
| `GET` | `/operator/channels/store-figures` | Gives, for each table of the channel store, the number of its rows and a digest of them. A store that was backed up and restored elsewhere has the figures of its source. It gives no content of a row. | [CO2](features/co2-the-change-of-backend.md) R25 |
| `POST` | `/operator/payments/inward-payments` | Injects an inward payment: money that another bank sends to an account here. It is booked at the next settlement window. A repeat with the same request id is harmless: it answers the same `inwardPaymentId`. | [CH5](features/ch5-simulated-clearing.md) R10 |
| `POST` | `/operator/payments/returned-outward-payments` | Says that an outward payment comes back, with a return reason. Its credit is booked at the next settlement window. Only a payment that a window has sent can come back, once. A repeat with the same request id is harmless. | [CH5](features/ch5-simulated-clearing.md) R12 |
| `POST` | `/operator/payments/recalls` | Recalls an inward payment: its payer's bank asks for the money back. The bank answers at once, by whether the account holds the money, and no window is needed. Once for each inward payment. A repeat with the same request id is harmless: it answers the same outcome. | [CH6](features/ch6-return-of-an-inward-payment-and-recalls.md) R30 |
| `POST` | `/operator/payments/settlement-windows` | Asks for a settlement window, which `bank-worker` carries out. A repeat with the same request id is harmless: it answers the same `windowNumber`. | [CH5](features/ch5-simulated-clearing.md) R11 |
| `GET` | `/operator/payments/settlement-windows/{windowNumber}` | Reads a settlement window: its state, and what is in its batch. | [CH5](features/ch5-simulated-clearing.md) R21 |
| `GET` | `/operator/payments/waiting-work` | Reads what waits for the backend: the instructions, the recalls and the clearing bookings, the longest first, with what the backend last said of each. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R20 |
| `GET` | `/operator/payments/refused-credits` | Reads the credits of simulated clearing that the backend refused, the last first, and how much money the bank holds for its customers because of them. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R21 |
| `GET` | `/operator/payments/inward-payments/{inwardPaymentId}` | Reads one inward payment: what became of its credit, and each debit that would send it back. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R22 |
| `GET` | `/operator/payments/store-figures` | Gives the same for the payments module's store. | [CO2](features/co2-the-change-of-backend.md) R25 |
| `POST` | `/operator/core/first-business-date` | Sets the first business date of the new core, once, with its calendar mode, which never changes. With no mode named it is the real calendar. A repeat is harmless: it answers `alreadySet`. | [CL1](features/cl1-business-date-and-clock.md) R10 |
| `GET` | `/operator/core/business-date` | Reads the new core's business date: its state, its calendar mode, whether the core is taking business, and on the real calendar when the date is due and how far it is behind. | [CL1](features/cl1-business-date-and-clock.md) R14 |
| `POST` | `/operator/core/closed-business-dates` | Asks for the close of the new core's business date, which `bank-worker` carries out in fast-forward. There a request may name a later date, up to 366 days on, and asks for the close of every business date up to it. On the real calendar a date closes when it is due, and a request for one that is not due is refused. A repeat is harmless: it answers `alreadyRequested`, and `alreadyClosed` once the date has closed. | [CL1](features/cl1-business-date-and-clock.md) R19, [PE3](features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R8 |
| `GET` | `/operator/core/closed-business-dates/{businessDate}` | Reads one business date of the new core, and what became of the request to close it. | [CL1](features/cl1-business-date-and-clock.md) R22 |
| `POST` | `/operator/core/ledger-currencies` | Makes a currency a ledger currency: one that the new core keeps its books in. It is never removed. A repeat is harmless: it answers `alreadyKept`. | [CL3](features/cl3-the-gl-and-the-posting-engine.md) R7 |
| `POST` | `/operator/core/gl-accounts` | Opens a GL account of the new core's chart, under the GL account number that the operator gives, in a ledger currency. Nothing of it ever changes. A repeat is harmless: it answers `alreadyOpen`. | [CL3](features/cl3-the-gl-and-the-posting-engine.md) R9 |
| `GET` | `/operator/core/gl-accounts` | Reads the chart: the ledger currencies and every GL account, with no balance. | [CL3](features/cl3-the-gl-and-the-posting-engine.md) R10 |
| `GET` | `/operator/core/gl-accounts/{glAccountNumber}` | Reads one GL account with its debits, its credits and its balance, as the books stand. | [CL3](features/cl3-the-gl-and-the-posting-engine.md) R22 |
| `GET` | `/operator/core/gl-accounts/{glAccountNumber}/balances/{businessDate}` | Reads the same as the books stood at the close of a business date. It never changes afterwards. | [CL3](features/cl3-the-gl-and-the-posting-engine.md) R22 |
| `GET` | `/operator/core/trial-balance` | Reads the trial balance as the books stand: for each ledger currency every GL account with its debits, its credits and its balance, the totals, and whether the currency is balanced. | [CL6](features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R4 |
| `GET` | `/operator/core/trial-balance/closed-business-dates/{businessDate}` | Reads the trial balance as the books stood at the close of a business date. It never changes afterwards. | [CL6](features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R5 |
| `POST` | `/operator/core/postings` | Makes a GL posting: lines against GL accounts that no accounts stand under, which balance for each currency. It may be given a value date, which is not after the business date and not before the first one. A posting that breaks a rule of bookkeeping is `refused`, with the reason. A repeat with the same posting reference is harmless: it answers `alreadyPosted`. | [CL3](features/cl3-the-gl-and-the-posting-engine.md) R20, [CL4](features/cl4-back-dated-postings-and-the-balance-on-any-date.md) R6 |
| `POST` | `/operator/core/reversals` | Reverses a posting, once, by a new posting with the sides exchanged, whether or not it names an account. A posting of interest is not reversed. The balance of each account that it names moves back, also below zero. Both postings stay in the books. A repeat with the same posting reference is harmless: it answers `alreadyPosted`. | [CL7](features/cl7-postings-to-an-account.md) R16, [PE2](features/pe2-accrual-and-interest-payment.md) R12 |
| `GET` | `/operator/core/postings/{postingId}` | Reads one posting with its lines, and the posting that reverses it when one does. | [CL3](features/cl3-the-gl-and-the-posting-engine.md) R21 |
| `POST` | `/operator/core/products` | Opens a product of the new core, under the product code that the operator gives: its currency, the GL account that its accounts stand under, and whether it pays interest, with the GL accounts of its interest and of the tax on it, its day count and its first tiers; and after how many business dates an account of it that nobody uses becomes dormant, if it is to. Nothing of it ever changes but its rates. A product that cannot be is `refused`, with the reason. A repeat is harmless: it answers `alreadyOpen`. | [PE1](features/pe1-products.md) R7, [PE2](features/pe2-accrual-and-interest-payment.md) R8, [PE4](features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R4, [PE5](features/pe5-dormancy-and-other-end-of-day-rules.md) R4 |
| `GET` | `/operator/core/products` | Reads every product, with its GL accounts, its dormancy period when it sets one, and no rates. | [PE1](features/pe1-products.md) R8, [PE2](features/pe2-accrual-and-interest-payment.md) R9, [PE4](features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R4, [PE5](features/pe5-dormancy-and-other-end-of-day-rules.md) R4 |
| `GET` | `/operator/core/products/{productCode}` | Reads one product, with its dormancy period when it sets one, and with every rate set of it: from which date each holds and to which, or which one replaced it. | [PE1](features/pe1-products.md) R8, [PE2](features/pe2-accrual-and-interest-payment.md) R9, [PE4](features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R4, [PE5](features/pe5-dormancy-and-other-end-of-day-rules.md) R4 |
| `POST` | `/operator/core/products/{productCode}/rate-sets` | Changes the rates of a product, from a business date that has not come. The rates of a date that has come never change. A change that cannot be is `refused`, with the reason. A repeat with the same request id is harmless: it answers `alreadyChanged`, with the same number. | [PE1](features/pe1-products.md) R12 |
| `GET` | `/operator/core/products/{productCode}/rates/{businessDate}` | Reads what a product pays on a date: the rate set that holds, its tiers, the part of a year that the date counts as, and the GL accounts of its interest and of the tax on it. | [PE1](features/pe1-products.md) R13, [PE2](features/pe2-accrual-and-interest-payment.md) R9, [PE4](features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R4 |
| `POST` | `/operator/core/customers` | Opens a customer of the new core, which gives it a customer number. Nothing of it ever changes. A repeat with the same request id is harmless: it answers `alreadyOpened`, with the same number. | [CL2](features/cl2-customers-and-accounts.md) R7 |
| `GET` | `/operator/core/customers/{customerNumber}` | Reads one customer, with its accounts and the product of each, in the order in which they were opened, and, for a customer that was taken on, the number of the batch that brought it. | [CL2](features/cl2-customers-and-accounts.md) R8, [MG3](features/mg3-the-load-path-in-the-new-core.md) R29 |
| `POST` | `/operator/core/customers/{customerNumber}/tax-data` | Sets what a customer gave the bank for the tax office: a tax number, a tax rate that the customer chose, and whether the customer is exempt. It holds from the business date or from a later one, and is never changed: another from the same date replaces it. No tax that was withheld changes by it. What cannot be is `refused`, with the reason. A repeat with the same request id is harmless: it answers `alreadySet`, with the same number. A request id that begins with `TKO-` is a load's, and is refused with `400`. | [PE4](features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R13 |
| `GET` | `/operator/core/customers/{customerNumber}/tax-data` | Reads the tax data of a customer, every record of it, with how long each holds, and how an interest payment of today would be taxed. The answer holds a tax number, which is personal data. | [PE4](features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R14 |
| `POST` | `/operator/core/accounts` | Opens an account for a customer of the new core under a product, which gives it its currency and the GL account that it stands under. The core gives it an account number. An account that cannot be is `refused`, with the reason. A repeat with the same request id is harmless: it answers `alreadyOpened`, with the same number. | [CL2](features/cl2-customers-and-accounts.md) R12, [PE1](features/pe1-products.md) R17 |
| `GET` | `/operator/core/accounts/{accountNumber}` | Reads one account of the new core, with its product, its state, the business date since which no customer has used it, the one in whose close it becomes dormant if none does, its balance, its amount on hold, its available balance, the line number of its last line, and its account freeze when it has one. For an account that was taken on it also gives the number of the batch that brought it, the day as at which it was taken on, the day on which it was first opened where it was kept before, and the day since which it was unused there. | [CL2](features/cl2-customers-and-accounts.md) R13, [MG3](features/mg3-the-load-path-in-the-new-core.md) R29, [CL7](features/cl7-postings-to-an-account.md) R18, [CL5](features/cl5-holds-account-freezes-and-account-states.md) R18, [PE5](features/pe5-dormancy-and-other-end-of-day-rules.md) R14 |
| `POST` | `/operator/core/credits` | Credits an account from a GL account that the operator names. It may be given a value date, which is not after the business date and not before the account was opened. A credit that cannot be is `refused`, with the reason and which kind it is of. A repeat with the same posting reference is harmless: it answers `alreadyPosted`. | [CL7](features/cl7-postings-to-an-account.md) R13 |
| `POST` | `/operator/core/debits` | Debits an account, to a GL account that the operator names. It may be given a value date, as a credit may. A debit of more than the available balance is `refused`. A repeat with the same posting reference is harmless: it answers `alreadyPosted`. | [CL7](features/cl7-postings-to-an-account.md) R13 |
| `POST` | `/operator/core/transfers` | Moves money from one account to another in the same currency, by one posting. It may be given a value date, one for both accounts. A transfer of more than the available balance is `refused`. A repeat with the same posting reference is harmless: it answers `alreadyPosted`. | [CL7](features/cl7-postings-to-an-account.md) R13 |
| `GET` | `/operator/core/accounts/{accountNumber}/lines/{afterLineNumber}` | Reads the lines of an account after a line number, 100 at most, with the balance of the same moment. `0` reads from the first line. | [CL7](features/cl7-postings-to-an-account.md) R19 |
| `GET` | `/operator/core/accounts/{accountNumber}/balances/{valueDate}` | Reads the balance of an account on a value date, as the books stand: a back-dated posting that counts from that day or before is in it. | [CL4](features/cl4-back-dated-postings-and-the-balance-on-any-date.md) R12 |
| `GET` | `/operator/core/accounts/{accountNumber}/balances/{valueDate}/closed-business-dates/{businessDate}` | Reads the same as the books stood at the close of a business date. It never changes afterwards. | [CL4](features/cl4-back-dated-postings-and-the-balance-on-any-date.md) R12 |
| `POST` | `/operator/core/holds` | Places a hold: it sets money of an account aside, so that no debit takes it. The balance stays, and the available balance falls. A hold of more than the available balance is `refused`. A repeat with the same request id is harmless: it answers `alreadyPlaced`. | [CL5](features/cl5-holds-account-freezes-and-account-states.md) R11 |
| `POST` | `/operator/core/released-holds` | Releases a hold, in whole. A repeat is harmless: it answers `alreadyReleased`. | [CL5](features/cl5-holds-account-freezes-and-account-states.md) R12 |
| `GET` | `/operator/core/accounts/{accountNumber}/holds` | Reads the holds of an account that are in place, with its balance, its amount on hold and its available balance of the same moment. | [CL5](features/cl5-holds-account-freezes-and-account-states.md) R20 |
| `POST` | `/operator/core/account-freezes` | Freezes an account, for debits or for all activity. An account has one account freeze at most. No freeze stands in the way of a reversal. A repeat with the same request id is harmless: it answers `alreadyPlaced`. | [CL5](features/cl5-holds-account-freezes-and-account-states.md) R14 |
| `POST` | `/operator/core/lifted-account-freezes` | Lifts an account freeze. A repeat is harmless: it answers `alreadyLifted`. | [CL5](features/cl5-holds-account-freezes-and-account-states.md) R15 |
| `POST` | `/operator/core/account-state-changes` | Makes an account dormant, makes it open again, or closes it. A closed account is never opened again. One that holds money, has a hold in place, is frozen or has accrued interest that does not round to zero is not closed, and neither is one to which a back-dated posting was booked on the business date. A repeat with the same request id is harmless: it answers `alreadyChanged`. | [CL5](features/cl5-holds-account-freezes-and-account-states.md) R17, [PE2](features/pe2-accrual-and-interest-payment.md) R26, [PE6](features/pe6-interest-after-a-back-dated-posting.md) R8, [PE5](features/pe5-dormancy-and-other-end-of-day-rules.md) R12 |
| `GET` | `/operator/core/accounts/{accountNumber}/state-changes/{afterAccountStateChangeId}` | Reads the changes of the state of an account with a higher id than the one of the path, 100 at most: from which state to which, why, on which business date and who asked, which is `eod` when EOD made the account dormant. It says whether there are more. `0` reads from the first. | [PE5](features/pe5-dormancy-and-other-end-of-day-rules.md) R14 |
| `GET` | `/operator/core/accounts/{accountNumber}/interest` | Reads the interest that an account has accrued since its last interest payment or write-off, with eight decimal places, what it rounds to, and the business date of its last accrual. For an account that was taken on under a product that pays interest it also gives the opening accrued interest and the day as at. | [PE2](features/pe2-accrual-and-interest-payment.md) R27; [MG3](features/mg3-the-load-path-in-the-new-core.md) R29 |
| `GET` | `/operator/core/accounts/{accountNumber}/accruals/{fromBusinessDate}` | Reads the accruals of an account from a business date on, 100 at most: the interest of each day, the balance that it was worked out from and the rate set that held. It says whether there are more. | [PE2](features/pe2-accrual-and-interest-payment.md) R28 |
| `GET` | `/operator/core/accounts/{accountNumber}/interest-payments/{afterInterestPaymentId}` | Reads the interest payments of an account with a higher interest payment id than the one of the path, 100 at most, each with the tax that was withheld from it, and says whether there are more. `0` reads from the first. | [PE2](features/pe2-accrual-and-interest-payment.md) R29, [PE4](features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R20 |
| `GET` | `/operator/core/accounts/{accountNumber}/interest-adjustments/{fromBusinessDate}` | Reads the interest adjustments of an account from a business date on, 100 at most: what the close of each date changed of the interest of the days before it, because of the postings with an earlier value date that were booked on it. It says whether there are more. | [PE6](features/pe6-interest-after-a-back-dated-posting.md) R21 |
| `GET` | `/operator/core/accounts/{accountNumber}/interest-adjustments/{businessDate}/days/{fromDate}` | Reads the days of the interest adjustment of an account for a business date, from a date on, 100 at most: the balance as it was, the balance as it is, the rate set that held and what the day's interest changed by. It says whether there are more. | [PE6](features/pe6-interest-after-a-back-dated-posting.md) R22 |
| `GET` | `/operator/core/accounts/{accountNumber}/interest-write-offs/{afterInterestWriteOffId}` | Reads the interest write-offs of an account with a higher interest write-off id than the one of the path, 100 at most, and says whether there are more. `0` reads from the first. | [PE6](features/pe6-interest-after-a-back-dated-posting.md) R23 |
| `POST` | `/operator/core/interest-payments` | Pays an account the interest that it has accrued up to the last close, without waiting for the first of a month: what an operator does before an account is closed. On the first of a month it is taken too, until that date is closing. It is given no amount and no date. The tax is withheld from it, and the answer has it. An account that is closed is `refused`, and so is one to which a posting with an earlier value date was booked on the business date. A repeat on the same business date is harmless: it answers `alreadyPaid`, with the same interest payment. | [PE2](features/pe2-accrual-and-interest-payment.md) R25, [PE4](features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R17 |
| `POST` | `/operator/core/interest-write-offs` | Writes off the interest that an account has accrued below zero: the bank gives up what it paid the account too much. It is given a reason and the amount that the operator expects it to give up, which is only compared, and no date. No money of the account moves. It is `refused` when the amount is another, when the account is closed, and when a posting with an earlier value date was booked to the account on the business date. A repeat on the same business date is harmless: it answers `alreadyWrittenOff`, with the same write-off. | [PE6](features/pe6-interest-after-a-back-dated-posting.md) R20 |
| `GET` | `/operator/core/interest-comparison` | Compares the interest that the GL owes with the interest that the accounts have accrued: for each interest payable that a product names, its balance from the posting lines against the sum of the rounded accrued interest of its accounts. It gives the accounts whose accrued interest is not the sum of their accruals and interest adjustments, 100 at most, with the number of all. | [PE2](features/pe2-accrual-and-interest-payment.md) R30 |
| `GET` | `/operator/core/tax-reports/{currency}/{firstMonth}/{lastMonth}` | Reads what the bank paid as interest and withheld as tax in 1 to 12 calendar months, in one currency, against the tax that the GL has booked in them: the figures that the bank would report to the tax office. It says whether the period has closed; the figures of one that has never change. A difference is a result. | [PE4](features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R21 |
| `GET` | `/operator/core/tax-reports/{currency}/{firstMonth}/{lastMonth}/lines/{afterAccountNumber}` | Reads the same report by account, 100 lines at most, after the account that the path names, and says whether there are more: its customer, its tax number, its interest, its tax, and how it was last taxed. The lines are always in one order. `0` reads from the first. The answer holds tax numbers, which are personal data. | [PE4](features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R22 |
| `GET` | `/operator/core/customers/{customerNumber}/single-customer-view` | Reads the single customer view of a customer: its accounts that are not closed, whether a deposit protection scheme protects each and what counts of it, their sum, and the part of the sum within the limit of the scheme and the part above. It is as the books stand, and no entitlement. The answer holds a name and balances, which are personal data. | [PE7](features/pe7-the-dcs-single-customer-view.md) R6 |
| `GET` | `/operator/core/single-customer-views/{afterCustomerNumber}` | Reads the same of every customer with a higher customer number than the one of the path, 100 at most, and says whether there are more. `C000000` reads from the first. The views of one answer are of one moment. | [PE7](features/pe7-the-dcs-single-customer-view.md) R7 |
| `GET` | `/operator/core/subledger-comparison` | Compares the subledger with the GL: for each GL account that has a subledger, the sum of the kept balances of its accounts against its balance from the posting lines. It gives the accounts whose balance row is not what their records say, 100 at most, with the number of all. | [CL6](features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R7 and R8, [PE5](features/pe5-dormancy-and-other-end-of-day-rules.md) R8 |
| `POST` | `/operator/core/proof-runs` | Proves the books: it makes the trial balance and the comparison at one moment, and records whether they agree. `core:books` in `/health` says what the last proof run found. Books that differ are a result, and stop nothing. A repeat with the same request id is harmless: it answers `alreadyRecorded`, and proves nothing again. A request id that begins with `EOD-` is refused: EOD proves the books under those, at the end of the close of each business date. | [CL6](features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R10, [PE3](features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R20 |
| `GET` | `/operator/core/proof-runs/{afterProofRunId}` | Reads the proof runs with a higher proof run id than the one of the path, 100 at most, and says whether there are more. `0` reads from the first. | [PE3](features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R21 |
| `GET` | `/operator/core/eod-runs/{businessDate}` | Reads the run of EOD for a business date: whether it has begun, is under way or has ended, and each of its steps with when it began, when it ended and what it counted. | [PE3](features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R22 |

## Requests

Each request below is written for the local run, whose operator listener is `http://127.0.0.1:14412`. The secret of the operator credential `local` is read from the AppHost's store of secrets. The `aspire` command writes a line or two of its own before the secret, so only its last line is taken:

```sh
OPERATOR_SECRET="$(aspire secret get Parameters:operator-credential-local --apphost src/AppHost | tail -n 1)"
```

### Start a feed

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/feeds \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"accountNumber": "99-0001-0000045-000", "currency": "NZD"}'
```

### See the feeds, and who may use which account

`/health` says how many feeds are stopped. This says which, since when and why, and it gives every other feed too:

```sh
curl -sS http://127.0.0.1:14412/operator/channels/feeds \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

A feed with no `checkedDateTime` has never agreed with the backend, and can be withdrawn. This reads the corporate customers, each with the accounts that it may use now:

```sh
curl -sS http://127.0.0.1:14412/operator/channels/corporate-customers \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

### Withdraw a feed that was started wrongly

A feed that was started in another currency than the account's, or for an account that the backend does not have, is stopped at its first run and stays so. As long as it has never agreed with the backend, it can be withdrawn. The request id is made up by the operator, as below under "Simulated clearing", and the reason is one line of 1 to 140 characters.

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/withdrawn-feeds \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-23-feed-1", "accountNumber": "99-0001-0000045-000", "reason": "Started in NZD, the account is in USD"}'
```

It is answered `withdrawn`, or `hasAgreed` when the feed is for good. Then start a feed for the account again, as above. A corporate customer that the withdrawn feed was given to is not given the new one: give it the account again, as below.

### Let a client read an account

Four requests, in this order. The first makes the corporate customer, under an id that the operator makes up: `local` for the local run.

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/corporate-customers \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"corporateCustomerId": "local"}'
```

The second starts a feed for the account, as above. The third gives the account to the corporate customer. As long as it has the account, no other can be given it.

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/corporate-customers/local/accounts \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"accountNumber": "99-0001-0000045-000"}'
```

The fourth issues a credential, whose secret the client presents with each request, as `Authorization: Bearer <the secret>`. The request id is made up by the operator, as below under "Simulated clearing".

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/corporate-customers/local/credentials \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-23-credential-1"}'
```

The answer holds the `credentialId`, which is no secret, and the `secret`. The bank keeps only a hash of it and never gives it again: hand it to the people who run the client's system, and keep no copy. When the answer was lost, the same request answers `alreadyIssued` with the `credentialId`. Withdraw that credential, and issue another under a new request id.

### End a corporate customer's use of an account

When an account was given to the wrong corporate customer, or is to go to another. The request id and the reason are as for a feed that is withdrawn:

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/corporate-customers/local/withdrawn-accounts \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-23-account-1", "accountNumber": "99-0001-0000045-000", "reason": "Given to the wrong corporate customer"}'
```

From its next request on the corporate customer is answered `unknownAccount` for the account. What it has pulled, it has. The account can then be given again, as above. The next corporate customer reads the whole feed, from its start, with what the one before it did. When the same one gets the account back, its cursors and the answers to its instructions are good as before.

### Replace or withdraw a credential

To replace a credential, issue a second one, as above, and give its secret to the client's people. Both are good until the first is withdrawn. A corporate customer that has two live credentials is answered `twoLive`: withdraw one first. This reads which there are:

```sh
curl -sS http://127.0.0.1:14412/operator/channels/corporate-customers/local/credentials \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

And this withdraws one, for good, also when it is the last:

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/withdrawn-credentials \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"credentialId": "8a1d5c0e7b2f4936a4e1c7d9b6f02e58"}'
```

### Confirm a business date that jumped

The backend's business date moves on by a day at a time. When it moves on by more days than `Channels:Intake:BusinessDateJumpLimit` allows, `/health` shows `channels:feeds` as `degraded`, with the date in `heldBusinessDate`. Entries are still served, and no statement is made. When the date is wrong, put it right in the backend: the bank goes on by itself. When it is right, confirm it:

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/confirmed-business-dates \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"businessDate": "2027-01-01"}'
```

It is answered `confirmed`. Every date before it then ends for each feed, and none can be taken back. Another date than the one at which the bank is held is answered `notHeld`.

### Carry the feeds over to another backend

A bank that is given another backend keeps its feeds in the one that they were filled from until an operator carries them over. This says what stands in the way, and changes nothing:

```sh
curl -sS http://127.0.0.1:14412/operator/channels/carry-overs/fineract/newcore \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

It is answered `ready`, or `notReady` with every reason, for the bank and for each feed. Ask it twice. Before the bank is stopped on the old backend, it says whether each feed is ready to leave: `arrivingSideChecked` is `false` then. Once `bank-api` runs on the new one, it also says whether each account is there, with the same balance.

When it is `ready` with `arrivingSideChecked` as `true`, this carries the feeds over, all of them or none:

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/carry-overs \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"from": "fineract", "to": "newcore"}'
```

It is answered `carriedOver`. With anything in the way it is `refused`, with every reason, and nothing has changed. Until then the bank serves every feed up to where it stood, and answers each instruction `503`. No carry-over is ever undone: the way back is a restore.

### Compare the two stores with those of another database

A database that was backed up and restored on another server has arrived as it left when the figures of its two stores are those of the source. They are of one moment only while nothing writes, so both hosts of the source have stopped their work by then, and the target has had no carry-over:

```sh
curl -sS http://127.0.0.1:14412/operator/channels/store-figures \
  -H "Authorization: Bearer $OPERATOR_SECRET"
curl -sS http://127.0.0.1:14412/operator/payments/store-figures \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

### Simulated clearing

The operator stands for the other banks, and says when a settlement window happens. Nothing arrives and nothing comes back before a window. A recall is the exception: it is answered at once. Each `POST` below has a request id, which the operator makes up: 1 to 35 letters, digits and hyphens, new for each thing that is asked for. The date, what is asked for and a number make a good one, such as `2026-12-23-inward-1`. A request whose answer was lost is sent again as it was, with the same request id, and does nothing twice. The same request id with other content is answered `409`, `requestIdReused`.

#### Inject an inward payment

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/payments/inward-payments \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{
    "requestId": "2026-12-23-inward-1",
    "accountNumber": "99-0001-0000045-000",
    "amount": { "amount": "250.00", "currency": "NZD" },
    "payer": { "name": "Aroha Ngāta", "account": "12-3456-0123456-000" },
    "reference": "INV 20417"
  }'
```

#### Say that an outward payment comes back

The payment id is the one that the bank gave in its answer to the payment instruction. The return reason is one of `AC01`, `AC04`, `AC06`, `AG01`, `MD07` and `MS03`.

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/payments/returned-outward-payments \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-23-return-1", "paymentId": "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37", "returnReason": "AC04"}'
```

The payment id of a return instruction is answered `notAnOutwardPayment`: what a client sent back does not come back.

#### Recall an inward payment

The inward payment id is the one that the bank gave when the payment was injected. The money must have arrived, by a window that is settled:

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/payments/recalls \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-23-recall-1", "inwardPaymentId": "7c1e9a4b2d6f4c08b5a3e1f09d8c7b6a"}'
```

The answer is `recalled`, or `notCovered` when the account does not hold the money, or `refused` when the backend will not debit the account for the `reason` that is given, and each is for good. `503`, `unavailable`, is no outcome yet: the same request, sent again, tells it once there is one.

#### Ask for a settlement window, and read it

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/payments/settlement-windows \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-23-window-1"}'
```

The answer has the number of the window. It is `settled` when every credit of its batch is booked, or has ended because the backend refused it. `bookingsRefused` says how many did:

```sh
curl -sS http://127.0.0.1:14412/operator/payments/settlement-windows/1 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

### See what waits, and what was refused

`/health` says how much work waits too long for the backend, and since when. This says which it is, and what the backend last said of each booking:

```sh
curl -sS http://127.0.0.1:14412/operator/payments/waiting-work \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

A credit that the backend refused has ended, and is not in that list. This reads those: `reason` says why, and `heldForCustomers` is the money of outward payments that came back and could not be put on the account that they came out of:

```sh
curl -sS http://127.0.0.1:14412/operator/payments/refused-credits \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

And this reads one inward payment, by the id that the bank gave when the payment was injected:

```sh
curl -sS http://127.0.0.1:14412/operator/payments/inward-payments/7c1e9a4b2d6f4c08b5a3e1f09d8c7b6a \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

### The new core's business date

The new core stands beside the backend, and nothing of the bank uses it yet. It has a business date of its own, which an operator sets once. The calendar mode is chosen with it: `fastForward` for a local run, in which a date closes when an operator asks, or `realCalendar`, in which a date closes when it is due. Neither the date nor the mode can be changed afterwards.

#### Set the first business date

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/first-business-date \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"firstBusinessDate": "2026-11-01", "calendarMode": "fastForward"}'
```

It is answered `set`. A core that has another first business date, or the other mode, answers `setOtherwise`, with what it has. The real calendar takes no date that New Zealand has not reached: that is answered `laterThanCalendar`.

#### Read the business date

```sh
curl -sS http://127.0.0.1:14412/operator/core/business-date \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

#### Close the business date, and read what became of it

In fast-forward. The request names the business date, so a repeat closes nothing twice. It may name a later date instead, up to 366 days on, and `bank-worker` then closes every business date up to that one, in order:

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/closed-business-dates \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"businessDate": "2026-11-01"}'
```

It is answered `recorded`, and `bank-worker` closes the date at its next tick. A date that is further on than 366 days is answered `tooFarAhead`, with the latest date that a request may name. This says whether the date has closed:

```sh
curl -sS http://127.0.0.1:14412/operator/core/closed-business-dates/2026-11-01 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

`state` is `closed` when the date has closed, and the `closeRequest` is `done`. On the real calendar a request for a date that is not due becomes `refused`, with the reason `notDue`.

### The new core's books

The new core keeps its books in the currencies that an operator adds, in GL accounts that an operator opens. A new core has neither. Each of these requests that changes something needs a business date, and is answered `503`, `unavailable`, while the core has none or is closing it, and on the real calendar while the date is due. The repeat of a posting is answered from the posting that exists also then.

#### Keep a currency

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/ledger-currencies \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"currency": "NZD"}'
```

It is answered `kept`, and `alreadyKept` from then on. A ledger currency is never removed.

#### Open a GL account

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/gl-accounts \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"glAccountNumber": "1010-NZD", "name": "Settlement (NZD)", "glAccountType": "asset", "currency": "NZD", "hasSubledger": false}'
```

It is answered `opened`. The type is `asset`, `liability`, `equity`, `income` or `expense`, and only a liability can have a subledger, which is to say accounts under it. A GL account never changes: one that was opened wrongly stays, and the right one is opened under another number. A number that is taken by another GL account is answered `openOtherwise`, with what that one holds.

#### Read the chart

```sh
curl -sS http://127.0.0.1:14412/operator/core/gl-accounts \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

#### Make a GL posting

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/postings \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"postingReference": "OP-2026-12-24-capital-1", "narrative": "Capital paid in", "lines": [
        {"glAccountNumber": "1010-NZD", "side": "debit", "amount": {"amount": "1000000.00", "currency": "NZD"}},
        {"glAccountNumber": "3010-NZD", "side": "credit", "amount": {"amount": "1000000.00", "currency": "NZD"}}]}'
```

It is answered `posted`, with the `postingId` that the core gave it and its two dates. The posting reference is the operator's own, new for each posting, and begins with `OP-`. The same request again is answered `alreadyPosted`, and posts nothing. The same reference with other lines is answered `refused`, with the reason `referenceUsed`.

#### Read a posting

By the id that the core gave it:

```sh
curl -sS http://127.0.0.1:14412/operator/core/postings/17 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

#### Reverse a posting

A posting is never changed or removed. A wrong one is reversed, by a new posting with a reference of its own:

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/reversals \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"postingReference": "OP-2026-12-24-capital-1-undo", "reversesPostingId": "17", "narrative": "Booked in the wrong currency"}'
```

It is answered `posted`. The reversal is booked on the business date, with the value date of the posting that it reverses. A posting is reversed once, and a reversal is not reversed. A posting that names an account is reversed in the same way, and the balance of the account moves with it, also below zero, and also when the account is frozen or dormant. One that names a closed account is not: it is answered `refused`, with the `reasonKind` `business` and `accountClosed`. Only a movement is reversed: a posting that the bank made by itself, such as an interest payment, is answered `refused`, with `notAMovement` and its `postingKind`. A request that cannot be for another reason is answered `refused`, with the `reasonKind` `bookkeeping`.

#### Read the balance of a GL account

```sh
curl -sS http://127.0.0.1:14412/operator/core/gl-accounts/1010-NZD \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

And this reads it as the books stood at the close of a business date:

```sh
curl -sS http://127.0.0.1:14412/operator/core/gl-accounts/1010-NZD/balances/2026-11-01 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

#### Read the trial balance

```sh
curl -sS http://127.0.0.1:14412/operator/core/trial-balance \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

It is answered with each ledger currency, in the order of the codes: its GL accounts with their debits, credits and balances, the totals, and `balanced`. `balanceSide` says on which side of the books a balance stands. A posting that does not balance is never booked, so `balanced` is `true` in a bank whose code is right.

#### Read the trial balance of a closed business date

```sh
curl -sS http://127.0.0.1:14412/operator/core/trial-balance/closed-business-dates/2026-11-01 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

It is answered with the same, as the books stood when that date closed, with `businessDate`. A posting that was booked later is not in it, also when its value date is earlier. A date that is still open is answered `notClosed`.

### The new core's products and their rates

An account of the new core runs under a product. The operator gives each product its product code, of 1 to 20 capital letters, digits and hyphens. The core reads nothing from a code: that `SNZD` is a savings product in NZD is only how the operator names it. The new core has no products until they are opened. Each of the two requests that change something needs a business date, and is answered `503`, `unavailable`, while the core has none or is closing it.

#### Open a product

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/products \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"productCode": "SNZD", "name": "Savings account (NZD)", "currency": "NZD", "glAccountNumber": "2010-NZD", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-NZD", "interestPayableGlAccountNumber": "2020-NZD", "taxPayableGlAccountNumber": "2030-NZD", "dayCount": "actual365", "dormancyPeriodDays": 365, "tiers": [{"fromAmount": {"amount": "0.00", "currency": "NZD"}, "annualRate": "3.65"}]}'
```

It is answered `opened`. The tiers are the rates of the first rate set, which holds from the business date. A tier begins from its amount, the first one from zero, and its annual rate is a percentage a year, from `0` to `100`, with at most four decimal places. The only day count that the core knows is `actual365`. The interest of the product is booked to the two GL accounts that it names, the interest expense and the interest payable. Both are in its currency and have no subledger; the first is an expense and the second a liability. The tax that is withheld from it is booked to a third, the tax payable, another liability of the same kind. A product that pays no interest is opened with `"paysInterest": false`, and with none of these five fields. Any product may set a dormancy period, `dormancyPeriodDays`, a whole number from `1` to `9999`: an account of it that no customer has used for so many business dates becomes dormant. A product that is opened without the field sets none.

It is answered `refused` when the core does not know the day count (`unknownDayCount`), when there is no such GL account (`unknownGlAccount`), when no accounts stand under it (`noSubledger`), when it is in another currency, which is given (`wrongCurrency`), and when its interest cannot be booked to a GL account that it names for it (`interestGlAccount`, with the number and, as `found`, `unknown`, `wrongCurrency`, `hasSubledger`, `wrongType` or `otherRole`), or the tax on it to its tax payable (`taxGlAccount`, with the same two). `otherRole` is for a GL account that another product names in the other role: what the bank owes its customers in interest and what it owes the tax office are never in one GL account. A product never changes but for its rates, and is never removed: one that was opened wrongly stays, and the right one is opened under another code. A code that another product has is answered `openOtherwise`, with what that one was opened with.

#### Read every product

```sh
curl -sS http://127.0.0.1:14412/operator/core/products \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

#### Read a product

```sh
curl -sS http://127.0.0.1:14412/operator/core/products/SNZD \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

It is answered with the product and its `rateSets`, in the order in which they were written. Each has the date from which it holds, and `holdsToDate` when another follows it. One that has `replacedBy` holds on no date: the rate set of that number was written later, from the same date.

#### Change the rates of a product

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/products/SNZD/rate-sets \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-25-rates-1", "holdsFromDate": "2026-11-20", "tiers": [{"fromAmount": {"amount": "0.00", "currency": "NZD"}, "annualRate": "4.38"}]}'
```

It is answered `changed`, with the `rateSetNumber`. The request id is made up by the operator, new for each change. Sent again, the same request is answered `alreadyChanged`, with the same number, and the same request id with anything else in the request is answered `409`, `requestIdReused`. The new rates hold from `holdsFromDate`, which is after the business date, until the next date from which others hold. A change that was wrong is put right before its date by another one from the same date, which replaces it. The one that replaces it holds from that date on, also over a change that is made later for an earlier date: make that change from the later date too.

It is answered `refused` when there is no such product (`unknownProduct`), when the product pays no interest (`paysNoInterest`), when the tiers are in another currency than the product, which is given (`wrongCurrency`), and when the date is not after the business date, which is given (`notAfterBusinessDate`).

#### Read the rates on a business date

```sh
curl -sS http://127.0.0.1:14412/operator/core/products/SNZD/rates/2026-11-20 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

The date may be one that has not come. For one that has, the answer never changes. A date before the product was opened is answered `notOpenOnDate`, with the date on which it was.

### The new core's customers and accounts

The new core issues the customer number and the account number itself. Each of the two requests that open something has a request id, which the operator makes up, new for each. Sent again, the same request is answered `alreadyOpened`, with the number that the first was given, on any later day. The same request id with anything else in the request is answered `409`, `requestIdReused`. A new request needs a business date, and is answered `503`, `unavailable`, while the core has none or is closing it. A request id that begins with `TKO-` is answered `400`, here and where a hold or an account freeze is placed: those are the core's own, for what it takes on ([MG3](features/mg3-the-load-path-in-the-new-core.md) R20).

#### Open a customer

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/customers \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-24-customer-1", "customerKind": "person", "name": "Aroha Ngata"}'
```

It is answered `opened`, with the `customerNumber`. The first customer of a new core is `C100001`. The kind is `person` or `organisation`. A customer never changes and is never removed, so a name that was typed wrongly stays. It is answered `refused`, with `noCustomerNumberLeft`, when the core has issued every customer number that it has.

#### Read a customer

```sh
curl -sS http://127.0.0.1:14412/operator/core/customers/C100001 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

#### Set the tax data of a customer

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/customers/C100001/tax-data \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-11-01-tax-1", "holdsFromDate": "2026-11-01", "taxNumber": "49091850", "chosenRate": "17.5", "exempt": false}'
```

It is answered `set`, with a `taxDataNumber`, which is 1 for the first of the customer. `taxNumber` and `chosenRate` may be left out: the customer has given no number, or has chosen no rate. The tax rule of the bank is `nzRwt`: a tax number is an IRD number of eight or nine digits, a person may choose 10.5, 17.5, 30, 33 or 39, and an organisation 28, 33 or 39. A customer who has given no IRD number is taxed at 45, one who has chosen no rate at 33 or, for an organisation, at 28, and one who is exempt not at all. It is answered `refused` for a customer who is not there (`unknownCustomer`), from a date before the business date (`beforeBusinessDate`), and when the tax rule does not allow it (`taxDataNotAllowed`), with the word of the rule in `ruleReason`: `rateWithoutTaxNumber`, `exemptWithoutTaxNumber` or `rateNotOffered`. A tax number that the rule does not read is answered `400`, `invalidRequest`, and the answer does not repeat it.

#### Read the tax data of a customer

```sh
curl -sS http://127.0.0.1:14412/operator/core/customers/C100001/tax-data \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

`holdsNow` is the number of the record that holds on the business date, and `treatment` and `rate` say how an interest payment of that date is taxed.

#### Open an account

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/accounts \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-24-account-1", "customerNumber": "C100001", "productCode": "SNZD"}'
```

It is answered `opened`, with the `accountNumber`. The first account of a new core is `99-0001-0500007-000`. The account runs under the product for good, in the currency of the product and under its GL account. It is answered `refused` when there is no such customer (`unknownCustomer`) or no such product (`unknownProduct`), and when the core has issued every account number that it has (`noAccountNumberLeft`).

#### Read an account

```sh
curl -sS http://127.0.0.1:14412/operator/core/accounts/99-0001-0500007-000 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

It is answered with the `productCode`, which an account that was opened before there were products does not have; the `accountState`, which is `open`, `dormant` or `closed`; the `unusedSinceDate`, which is the latest of the date on which the account was opened, the business date of its last credit, debit or transfer, and the one on which it was last made open again; the `dormancyDate`, for an account that is `open` and whose product sets a dormancy period, which is the business date in whose close it becomes dormant when no customer uses it before; the `balance`; the `amountOnHold`; the `availableBalance`, which is the balance less the amount on hold and is what a debit is checked against; and the `lastLineNumber`, which is `0` until a posting names the account. An account that is frozen has an `accountFreeze` too. An account number whose digits do not pass the check is answered `400`, and not `unknownAccount`.

### The new core's account postings

A credit, a debit and a transfer each make one posting. As with a GL posting, the posting reference is the operator's own, new for each posting, and begins with `OP-`. Sent again, the same request is answered `alreadyPosted`, with the same `postingId`, on any later day, and moves nothing. The same reference with another account, amount or GL account is answered `refused`, with the reason `referenceUsed`.

A refusal has a `reasonKind`: `business` when the bank will not do it, and `bookkeeping` when the ledger will not record it. Nothing is written, and the same reference can be used again.

A new posting needs a business date, and is answered `503`, `unavailable`, while the core has none or is closing it.

#### Credit an account

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/credits \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"postingReference": "OP-2026-12-24-credit-1", "accountNumber": "99-0001-0500007-000", "amount": {"amount": "500.00", "currency": "NZD"}, "glAccountNumber": "1010-NZD", "narrative": "Paid in at the counter"}'
```

It is answered `posted`, with the `postingId` and its two dates. `glAccountNumber` is the other side of the credit: the GL account that the money comes from, in the same currency, with no accounts under it.

With a `valueDate` it counts from an earlier day, and is booked on the business date all the same:

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/credits \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"postingReference": "OP-2026-12-25-credit-7", "accountNumber": "99-0001-0500007-000", "amount": {"amount": "50.00", "currency": "NZD"}, "glAccountNumber": "1010-NZD", "valueDate": "2026-11-02", "narrative": "Paid in on the second, booked late"}'
```

A value date after the business date is answered `refused`, with `valueDateAfterBusinessDate`, and one before the account was opened with `valueDateBeforeOpening`. The value date is part of what a repeat repeats: the same reference with another one is `referenceUsed`. A debit, a transfer and a GL posting take the field in the same way.

#### Debit an account

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/debits \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"postingReference": "OP-2026-12-24-debit-1", "accountNumber": "99-0001-0500007-000", "amount": {"amount": "20.00", "currency": "NZD"}, "glAccountNumber": "1010-NZD", "narrative": "Paid out at the counter"}'
```

A debit of more than is available is answered `refused`, with `insufficientFunds` and the `availableBalance`. One of an account that is closed, frozen or dormant is answered `refused` too: see "Holds, account freezes and account states" below.

#### Move money between two accounts

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/transfers \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"postingReference": "OP-2026-12-24-transfer-1", "fromAccountNumber": "99-0001-0500007-000", "toAccountNumber": "99-0001-0500023-000", "amount": {"amount": "200.00", "currency": "NZD"}, "narrative": "Rent"}'
```

The two accounts are in one currency. A wrong transfer is reversed, as any posting is: see "Reverse a posting" above.

#### Read the lines of an account

```sh
curl -sS http://127.0.0.1:14412/operator/core/accounts/99-0001-0500007-000/lines/0 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

The last segment is the line number to read after. It is answered with 100 lines at most, in the order of their line numbers. When the last of them is below `lastLineNumber` there are more: ask again, after that line number.

#### Read the balance of an account on a value date

As the books stand:

```sh
curl -sS http://127.0.0.1:14412/operator/core/accounts/99-0001-0500007-000/balances/2026-11-02 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

It is answered with the `credits`, the `debits` and the `balance` of the postings that count from that day or before. A back-dated posting changes it. As the books stood at the close of a business date, which nothing changes afterwards:

```sh
curl -sS http://127.0.0.1:14412/operator/core/accounts/99-0001-0500007-000/balances/2026-11-02/closed-business-dates/2026-11-03 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

### Holds, account freezes and account states

An operator can restrain an account of the new core in three ways, and none of them moves money. A **hold** sets an amount aside. An **account freeze** stops debits, or all activity. The **account state** is `open`, `dormant` or `closed`. Each request says why, in a `reason` of 1 to 140 characters, which is kept with who asked, and by which nothing decides. A request that cannot be is answered `refused`, with a reason of the bank's business, and writes nothing.

| The account | Money comes in | Money leaves | A hold is placed | A reversal |
|---|---|---|---|---|
| Is `dormant` | Yes | `accountDormant` | `accountDormant` | Yes |
| Is frozen, for `debits` | Yes | `accountFrozen` | `accountFrozen` | Yes |
| Is frozen, for `allActivity` | `accountFrozen` | `accountFrozen` | `accountFrozen` | Yes |
| Is `closed` | `accountClosed` | `accountClosed` | `accountClosed` | `accountClosed` |

An account whose `unusedSinceDate` is after the business date is refused a credit, a debit, a transfer and a change to `open`, with `unusedSinceLaterDate` and that date. No request leaves an account so. Its row was loaded or put right by hand, and the comparison of the subledger with the GL names it.

Three of the five requests below have a request id, new for each, as opening an account has. Sent again, the same request is told what the first did, on any later day. The same request id with anything else in the request is answered `409`, `requestIdReused`. A new request needs a business date, and is answered `503`, `unavailable`, while the core has none or is closing it.

#### Place a hold

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/holds \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-25-hold-1", "accountNumber": "99-0001-0500007-000", "amount": {"amount": "120.00", "currency": "NZD"}, "reason": "Cheque 000117 under inquiry"}'
```

It is answered `placed`, with the `holdId`. A hold of more than the available balance is answered `refused`, with `insufficientFunds` and the `availableBalance`. A hold has no end date: it is in place until it is released, and nothing takes the money that it sets aside.

#### Release a hold

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/released-holds \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"holdId": "1", "reason": "Inquiry closed, cheque paid"}'
```

It is answered `released`, and `alreadyReleased` from then on. It has no request id. A hold is released in whole, also when its account is frozen or dormant.

#### Read the holds of an account

```sh
curl -sS http://127.0.0.1:14412/operator/core/accounts/99-0001-0500007-000/holds \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

It is answered with every hold that is in place. Their amounts add up to the `amountOnHold`.

#### Freeze an account

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/account-freezes \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-25-freeze-1", "accountNumber": "99-0001-0500007-000", "blocks": "debits", "reason": "Order of the District Court, CIV-2026-085-113"}'
```

It is answered `placed`, with the `accountFreezeId`. `blocks` is `debits` or `allActivity`. An account that is frozen already is answered `refused`, with `alreadyFrozen` and the freeze that is in place: to change what it blocks, lift it and place another.

#### Lift an account freeze

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/lifted-account-freezes \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"accountFreezeId": "1", "reason": "Order discharged"}'
```

It is answered `lifted`, and `alreadyLifted` from then on. A debit that was refused while the freeze was in place is posted when it is sent again, under the same reference.

#### Change the state of an account

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/account-state-changes \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-25-close-1", "accountNumber": "99-0001-0500007-000", "accountState": "closed", "reason": "Closed at the request of the customer"}'
```

It is answered `changed`, with the `fromAccountState` and the `accountState`. A `requestId` that begins with `EOD-` is answered `400`: EOD makes its own changes of state under such ids. **Closed is for good.** An account is closed when its balance is zero, nothing is on hold and it is not frozen, and is answered `refused` until then, with `balanceNotZero`, `holdsInPlace` or `accountFrozen`. An account that has accrued interest is answered `refused`, with `accruedInterest` and what it rounds to: pay it off the cycle, as below, empty the account, and close it, all on one business date. One whose accrued interest is below zero has nothing to be paid: write it off, as below. An account to which a posting with an earlier value date was booked on the business date, or a reversal of an old one, is answered `refused`, with `backDatedToday` and the `businessDate`: what the posting changes of its interest is worked out when that date closes, and the account can be closed on the next one. A closed account is still read, with its lines.

#### Read the changes of state of an account

```sh
curl -sS http://127.0.0.1:14412/operator/core/accounts/99-0001-0500007-000/state-changes/0 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

It is answered with the `stateChanges`, in the order in which they were made, each with its `accountStateChangeId`, the `fromAccountState` and the `accountState`, the `reason`, the `changedDate` and who asked, in `changedBy`. When `more` is `true`, the account has more: read on after the last id that is given. An account whose state never changed has none.

### The interest of the new core's accounts

EOD accrues the interest of each business date, and pays it on the first day of a month. No request makes an accrual or an interest adjustment, and none gives an amount.

#### Read the interest of an account

What it has accrued since its last interest payment or write-off:

```sh
curl -sS http://127.0.0.1:14412/operator/core/accounts/99-0001-0500007-000/interest \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

The accruals that this is the sum of, with the interest adjustments below, from a business date on:

```sh
curl -sS http://127.0.0.1:14412/operator/core/accounts/99-0001-0500007-000/accruals/2026-11-01 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

And the interest payments, from the first:

```sh
curl -sS http://127.0.0.1:14412/operator/core/accounts/99-0001-0500007-000/interest-payments/0 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

`accruedInterest` has eight decimal places, and `roundedAccruedInterest` is what an interest payment would pay now. Each accrual has the `balance` that it was worked out from, and the `rateSetNumber` of the rates that held. The two lists have 100 items at most. When `more` is `true`, the next request names the day after the last accrual, or the `interestPaymentId` of the last interest payment.

#### Read what postings with an earlier value date changed

A posting with an earlier value date, or a reversal of an old one, changes what an account held on past days. The close of the business date on which it was booked works out what that changes of the interest of those days, and adds it to the accrued interest as one interest adjustment. No accrual and no interest payment changes. The interest adjustments of an account, from a business date on:

```sh
curl -sS http://127.0.0.1:14412/operator/core/accounts/99-0001-0500007-000/interest-adjustments/2026-11-01 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

And the days of one of them, named by its `businessDate`, from a date on:

```sh
curl -sS http://127.0.0.1:14412/operator/core/accounts/99-0001-0500007-000/interest-adjustments/2026-12-05/days/2026-11-01 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

Each day has the balance as it was, the balance as it is, and the `amount` that its interest changed by, up or down. An account that has no interest adjustment of the business date is answered `noAdjustment`. When `more` is `true`, the next request names the day after the last one of the list.

#### Pay the interest of an account off the cycle

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/interest-payments \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"accountNumber": "99-0001-0500007-000"}'
```

It is answered `paid`, with the interest payment: the accrued interest up to the close of the day before, with eight decimal places, and the `amount`, which is that figure rounded. `tax` is what was withheld from it, with the `treatment` and the `rate` that the tax data of the customer gave, and `netAmount` is what the customer keeps. Neither is there when the product names no GL account of tax. The same request again on that business date is answered `alreadyPaid`, with the same interest payment. An account whose accrued interest rounds to zero is answered `nothingToPay`. An account to which a posting with an earlier value date was booked on the business date, or a reversal of an old one, is answered `refused`, with `backDatedToday` and the `businessDate`: ask again on the next business date. An account that is frozen or dormant is paid like any other.

#### Write off accrued interest below zero

A posting with an earlier value date, or a reversal of an old one, can take back interest that was paid. The accrued interest of the account is then below zero, and what the account earns next raises it again. An account that earns too little for that, or that is to be closed, is written off:

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/interest-write-offs \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"accountNumber": "99-0001-0500007-000", "expectedAmount": {"amount": "3.00", "currency": "NZD"}, "reason": "The credit of 2026-11-01 was booked in error"}'
```

The `expectedAmount` is the accrued interest of the account as it was read, rounded and without its sign. It is answered `writtenOff`, with the write-off: the accrued interest that it gave up, below zero and with eight decimal places, and the `amount`, which is that figure rounded and without its sign. The accrued interest is zero from then on, and the balance of the account has not moved. The same request again on that business date is answered `alreadyWrittenOff`, with the same write-off. An account whose accrued interest does not round to an amount below zero is answered `nothingToWriteOff`. When it rounds to another amount than the expected one, the answer is `refused`, with `notTheExpectedAmount`, the `accruedInterest` and the `amount` as they are now: look at what changed before asking again. An account to which a posting with an earlier value date was booked on the business date, or a reversal of an old one, is answered `refused`, with `backDatedToday` and the `businessDate`: read the accrued interest again on the next business date. The interest write-offs of an account, from the first:

```sh
curl -sS http://127.0.0.1:14412/operator/core/accounts/99-0001-0500007-000/interest-write-offs/0 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

#### Compare the interest of the GL with that of the accounts

```sh
curl -sS http://127.0.0.1:14412/operator/core/interest-comparison \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

It is answered with `interest`, which is `agree` or `differ`, at any moment, also while EOD pays or accrues. Each GL account of `glAccounts` is an interest payable that a product names. Its `glBalance` is what the bank owes by its books, and its `accruedInterest` what its accounts have accrued, each rounded by itself. A difference is a result, and stops nothing: a GL posting of an operator to that GL account makes one.

#### Read a tax report

The figures of one month are those that the bank would report to the tax office for it, in each currency by itself. The request names the first month and the last, 12 at most:

```sh
curl -sS http://127.0.0.1:14412/operator/core/tax-reports/NZD/2026-12/2026-12 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

`interest` and `taxWithheld` are those of the customers who are taxed, and `exemptInterest` is beside them. `tax` is `agree` when the tax that was withheld is what the GL accounts of tax were credited with in the period. `periodClosed` says whether the last date of it has closed: until then more may be paid in it. A currency that the core keeps no books in is answered `unknownCurrency`. The report by account, from its first line:

```sh
curl -sS http://127.0.0.1:14412/operator/core/tax-reports/NZD/2026-12/2026-12/lines/0 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

`more` says that there are more than the 100 lines of an answer. The next request names the `accountNumber` of the last one in place of `0`. An account number that no account has is answered `unknownAccount`.

#### Read a single customer view

What a customer has at the bank, as the deposit protection scheme looks at it. The scheme is New Zealand's Depositor Compensation Scheme, the DCS:

```sh
curl -sS http://127.0.0.1:14412/operator/core/customers/C100001/single-customer-view \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

It is answered `found`, with the `limit` of the scheme and the accounts of the customer that are not closed. Of an account that is `protected`, `principal` is what counts of its balance and `interest` what counts of its accrued interest, before tax. One that is not says why, in `notProtectedReason`: under the DCS an account in another currency than NZD is `foreignCurrency`. `total` is the sum of every `protectedAmount`, `cover` the part of it within the limit, and `excess` the rest. A customer number that no customer has is answered `unknownCustomer`. The views of every customer, from the first:

```sh
curl -sS http://127.0.0.1:14412/operator/core/single-customer-views/C000000 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

`more` says that there are more than the 100 views of an answer. The next request names the `customerNumber` of the last one. A view is as the books stand, and no entitlement of the customer: [PE7](features/pe7-the-dcs-single-customer-view.md) says what it does not see.

### The two proofs of the new core's books

The trial balance and the comparison of the subledger with the GL are the two proofs of the books. They prove that the figures agree, and not that a posting was right.

#### Compare the subledger with the GL

```sh
curl -sS http://127.0.0.1:14412/operator/core/subledger-comparison \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

It is answered with each GL account that has a subledger: the sum of the kept balances of its accounts, its balance from the posting lines, and the difference. `accounts` holds the accounts whose balance row is not what their records say, with the words for what differs. The last of them, `unusedSince`, is for the date since which no customer has used the account: `unusedSinceDate` is the one that the bank keeps, and `recordsUnusedSinceDate` the one that its opening, its postings and its changes of state give. For an account that was taken on, the day since which it was unused where it was kept before stands in the place of its opening. `accounts` is empty when `differingAccounts` is `0`.

#### Prove the books

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/proof-runs \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-25-proof-1"}'
```

It is answered `recorded`, with the `proofRunId`, with `books`, which is `agree` or `differ`, and with how many things do not hold. The same request again is answered `alreadyRecorded`, with what the first found. To prove the books again, use a new request id, which does not begin with `EOD-`. When the books differ, `/health` has `core:books` `degraded` until a later proof run says that they agree, the log of the host that proved them has an entry of level `Error`, and the bank goes on. EOD proves the books too, at the end of the close of each business date, and that proof run is asked for by `eod`.

#### Read the proof runs

```sh
curl -sS http://127.0.0.1:14412/operator/core/proof-runs/0 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

It is answered with the first 100 proof runs, each with its request id, the business date on which it was made, and what it found. When `more` is `true`, the next request names the `proofRunId` of the last. EOD makes one for each business date that it closes, under the request id `EOD-PROOF-` and the date, so a year of closes is four requests.

### The run of a business date

```sh
curl -sS http://127.0.0.1:14412/operator/core/eod-runs/2026-11-03 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

It is answered with the `run`: `notBegun` while the date is open, `underWay` while it is closing, and `ended` once it is closed. A date that is closing for long stands at the first step whose `state` is not `ended`: the log of `bank-worker` says why, and the next tick of EOD takes that step up again. No route passes over a step. A date that closed before the bank had steps has none.
