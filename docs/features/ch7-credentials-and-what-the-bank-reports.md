---
title: "CH7: Credentials, and what the bank reports"
status: accepted
language: en
created: 2026-12-23
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/ch-channel-layer.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/adr/0007-operator-routes.md
  - docs/consumers/mywealth.md
  - docs/contracts/README.md
  - docs/operator-routes.md
  - docs/overview.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch3-the-statement-feed.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch6-return-of-an-inward-payment-and-recalls.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/co2-the-change-of-backend.md
---

# CH7: Credentials, and what the bank reports

The eighth item of the [CH roadmap](../roadmaps/ch-channel-layer.md) in the order of building. It relies on [ADR 0006](../adr/0006-form-of-the-outward-contract.md) for how authentication appears on the outward contract; on [ADR 0005](../adr/0005-the-channel-layer-owns-its-store.md) for who keeps a credential and for what belongs to the corporate customer and not to the credential; on [ADR 0007](../adr/0007-operator-routes.md) for how an operator route is written and how a repeat is made harmless; on [CH1](ch1-the-frame-of-the-outward-contract.md) for the frame and the stand-in that this item replaces; on [CH3](ch3-the-statement-feed.md) for the corporate customer and the accounts it may use; on [CH2](ch2-the-channel-store-the-backend-port-and-intake.md) and [CH9](ch9-the-fineract-adapter-reading.md) for the two health checks that this item adds to; and on [CH4](ch4-payment-instructions.md), [CH5](ch5-simulated-clearing.md) and [CH6](ch6-return-of-an-inward-payment-and-recalls.md) for the work that waits for the backend.

## Summary

CH7 does two things. It puts the mechanism of a credential in place of the stand-in of CH1: a secret that the bank issues to a corporate customer, keeps only as a hash, and can withdraw. And it makes the bank say more about itself: since when the backend cannot be reached and when it last answered, how its feeds stand, and which work has waited too long for the backend.

It adds:

- the contract change to version `0.6.0`: how a credential is presented, and what a client may rely on of one. It adds no route and no field. It was written with this spec, in [../contracts/v1/](../contracts/v1/), and was accepted with it (ADR 0006 point 14);
- in the channel store: the credential, as a record of its own, with the corporate customer it belongs to, the hash of its secret, who issued it, and who withdrew it;
- in `Channels`: the credential check, which the frame makes against the store for every request; and three operator routes, by which an operator issues a credential, withdraws one, and reads the credentials of a corporate customer;
- the end of the stand-in: the setting `Channels:StandInCredentials`, the check of it at a host's start, and the credential that the AppHost made;
- in the backend watch: the time of the backend's last answer and the time since which it has given none, in the health check `channels:backend`, in two gauges and in the log;
- in the health check `channels:feeds`: how many feeds there are, how many are stopped, and the oldest of their last checks that agreed; and from intake, for each feed, two gauges;
- in `Payments`: the health check `payments:waiting`, which says how much work has waited too long for the backend, and since when;
- under `tests/`: the bank under test issues its credentials through the operator routes, and the contract tests of what a consumer relies on of a credential.

When CH7 has landed, the repository has this new file:

```
database/schema/
  0009_credentials.sql
```

It adds no project and no package, and no contract example: no route and no shape changes. Nothing of the backend port and nothing of the Fineract adapter changes.

It leaves these to later items:

- version `1.0.0` of the outward contract. The user declares it (CH roadmap, section 7, row 27). With this item, how a credential is presented is fixed, which is what ADR 0006 point 15 waits for. The check that finds a breaking change is built by CH10 (CH roadmap, section 7, row 8);
- a credential that ends by itself at a time: when one is needed. A credential ends when an operator withdraws it (R17);
- a credential that may do less than its corporate customer may: read and not pay, or use some accounts and not others. Every credential of a corporate customer opens everything that corporate customer may use;
- taking an account away from a corporate customer: CH10 (CH3, "It leaves these to later items");
- a limit on how often a client may call, a wrong credential included: when one is needed (ADR 0006 point 44);
- when a credential was last presented, kept in the store: when someone needs it. Until then the trace of a request names its credential (R14);
- where TLS ends, and whether the health checks answer at the contract's address on the VPS: CO1 (ADR 0007, "What is left open");
- a judgement that a feed is too far behind, and a message sent to a person: CO1, with the viewer on the VPS. The bank gives the numbers (R28, R29);
- reading one feed, or one piece of waiting work, through an operator route: CH10 ([CH roadmap](../roadmaps/ch-channel-layer.md), section 5);
- how an operator's own credential is kept: it stays configuration (ADR 0007 point 20).

### The choices the roadmap left

The CH roadmap left these to this spec (item CH7, and section 7, rows 26 and 27). The last five rows are what CH2, CH3, CH4, CH5, CH6 and CH9 left to CH7 by name.

| Choice | Decided | Rule |
|---|---|---|
| The mechanism of a credential (row 26) | A secret that the client presents with each request, in the header `Authorization` with the scheme `Bearer`. Not OAuth2 client credentials, and not mutual TLS. The reasons are under "What was found while this spec was written". | R2, R3 |
| What the contract change is | The security scheme `credential` in place of `standIn`, the form of a secret, and the rules of a credential in prose. The header and the scheme stay. A minor version, `0.6.0`. | R1 to R4 |
| Who makes a secret | The bank, when an operator issues a credential. Nobody gives the bank a secret. | R8, R15 |
| What the bank keeps of a secret | The SHA-256 of it, and never the secret. | R8 |
| The form of a secret | The credential id, a point, and 43 characters made from 32 random bytes: 76 characters. On the contract it is an opaque string of at most 200 characters. | R3, R8 |
| How many credentials a corporate customer has | One, and a second while the first is being replaced. A key of the database keeps it to two that are not withdrawn. | R9 |
| Whether a credential expires | No. It is good until it is withdrawn. | R4, R17 |
| Issuing | An operator route with a request id. Its result holds the secret, once. | R15, R20 |
| A repeat of the request that issues | It makes no second credential, and it does not give the secret again: the bank no longer has it. | R16 |
| Replacing | Not an operation of its own: a second credential is issued, and the first is withdrawn when the client presents the second. | R18 |
| Withdrawing | An operator route that names a state. It holds from the next request. | R12, R17 |
| Whether the frame remembers a credential it has checked | No. It reads the store for every request. | R12 |
| What a request gets when the bank cannot check its credential | `500`, `internalError`, as for any read that fails. Never `unauthenticated`. | R13 |
| What becomes of the stand-in | It goes, with its setting, its check at a host's start and the AppHost's parameter. A leftover setting is read by nothing. | R21 |
| Operator credentials | Unchanged: configuration, as ADR 0007 point 20 says. | R22 |
| Version `1.0.0` (row 27) | Not declared here. It is the user's to declare, and this spec makes it possible. | |
| What the bank reports of its backend (CH9) | The time of its last answer and the time since which it has given none: two fields of `channels:backend`, two gauges, and the log. | R25 to R27 |
| What the bank reports of its feeds, in a health check (CH2, CH3) | Four fields of `channels:feeds`: how many feeds, how many stopped, how many with no check that agreed yet, and the oldest of the last checks that agreed. No account number: a health check asks for no credential. | R28 |
| What the bank reports for each feed (CH2, CH3) | Two gauges for each feed, with the account number as an attribute: whether it is stopped, and how long ago its check last agreed. `bank-worker` records them at the end of each run of intake. | R29 |
| What the bank reports of an instruction, a recall and a clearing booking that the backend does not answer for (CH4, CH5, CH6) | One health check, `payments:waiting`, in both hosts: how many of each have waited longer than a limit, and since when. The limit is a setting, five minutes when none is given. | R30 to R33 |
| A feed that is far behind (CH2) | Reported, not judged: the oldest time in `channels:feeds`, and each feed's gauge. No status changes because a feed is behind. | R28, R29 |

### What was found while this spec was written

Nothing was sent to Fineract for this spec, and its script was not run on a SQL Server. What is said of RFC 6749 is from memory and not from its text. `Contract.Tests` was run with the contract change in the tree, on 2026-12-23.

- **The stand-in already has the shape of the mechanism.** A secret in `Authorization`, with the scheme `Bearer`, keeps ADR 0006 point 64, and every request with it can be sent again unchanged (ADR 0006 point 28). What CH1 left undone is who makes the secret, where the bank keeps it, and how one is replaced and withdrawn. So the contract change is small: a client that presented a stand-in credential presents the bank's secret the same way.
- **OAuth2 client credentials would put a route on the contract that the contract's own rules do not allow.** The client would first ask a token route for a token, with its client id and its secret, and present the token after. That route's request is a form and not JSON, its result has the members `access_token`, `token_type` and `expires_in`, and its error has `error` and `error_description` (RFC 6749, sections 4.4 and 5). None of that is the JSON object, the names or the problem details of ADR 0006 points 26, 39 and 46. A token also ends by itself: a client then holds a request that was good a minute ago and is answered `unauthenticated` now, with nothing changed on its side but the time, which is the one thing ADR 0006 point 42 says a `4xx` never means. And the bank would become an issuer of tokens, with a signing key or a table of tokens to keep, for one consumer that it knows by name.
- **Mutual TLS would decide what CO1 has not decided, and would end the plain local run.** The credential would be a client certificate, so TLS would have to end in `bank-api` itself, or whatever ends it would have to hand the certificate on in a header that nothing else may set. Where TLS ends on the VPS is CO1's. Locally every listener speaks plain HTTP on the loopback interface, so that a developer's machine needs no trusted certificate (SK3 R19), and the contract tests call `bank-api` the same way. The first consumer's own credential today is one key in a header ([../consumers/mywealth.md](../consumers/mywealth.md), section 7), which is the nearest of the three to a secret presented with each request.
- **What a secret presented with each request costs.** The secret is long-lived, and it travels with every request. Whoever reads one request can make every request until the credential is withdrawn. Against that stand TLS outside a single machine (ADR 0006 point 64), a secret that the bank cannot give out again because it does not have it (R8), and a withdrawal that holds from the next request (R12). It is the weakest of the three mechanisms and the only one that fits the contract as it is. A second mechanism beside it would be a compatible change: a second security scheme, and the first still taken.
- **A plain hash is enough for this secret.** A password is hashed slowly and with a salt because a person chose it, and it can be guessed. A secret of R8 holds 256 bits from the operating system's random number generator. No table of likely secrets exists for it, and no number of guesses finds it. A slow hash would be paid on every request, for nothing.
- **The credential id travels inside the secret.** The frame has to find the row before it can compare anything. With the id in front of the random part, it reads one row by its primary key, and compares two hashes of 32 bytes in a fixed time. The other way was a unique index over the hash and a look by it. The id is not a secret (R7), and it gives an operator, a log entry and a trace a name for a credential that tells nothing.
- **ADR 0007 says two things about a secret in a response.** Its point 26 says that a response of an operator route never holds a secret. Its point 39 says that a body may hold "a secret that was just issued", in CH7, and logs no body for that reason. The second is right: a secret that the bank makes has to reach the operator once. R20 says where, and ADR 0007 point 26 is amended.
- **The first answer of the request that issues cannot be given twice.** ADR 0007 point 31 gives a repeat with the same request id "the first answer". The first answer here holds the secret, and after it the bank holds only the hash. So a repeat is told that the credential was issued, and which one, and no more (R16). Nothing is done twice, which is what point 31 is for. An operator who lost the answer withdraws that credential and issues another. ADR 0007 point 31 is amended.
- **"One secret in both sets" has no case left.** ADR 0007 point 17 stops a host whose configuration has one secret as an operator credential and as a corporate customer's credential. A corporate customer's credential is no longer in a host's configuration, and the bank makes its secret, so a host has nothing to compare at its start. The two sets are apart by where they are kept (R22).
- **A good credential now always has a corporate customer.** A stand-in credential whose name was no corporate customer's id was a good credential with nobody behind it (CH3 R11), and CH3 R17 gave it `unknownAccount`. A credential of R6 is issued for a corporate customer that is there. That case of CH3 R17 goes.
- **The credential check needs the store, and CH1's did not.** CH1 R19 decided "before the path is matched and before a byte of the body is read", from the host's configuration. It still decides before either, and now reads one row first. So a `bank-api` whose database does not answer cannot say whether a credential is good. It must not say `unauthenticated`: that tells a client to stop until a person acts (ADR 0006 point 42). The read that fails is a fault, as it is for the feed (CH3, "What these rules do not see"), and the status `500` says "may succeed later", which is true (R13).
- **A health check asks for no credential, and answers where the contract is served** (SK3 R14; ADR 0007, "What is left open"). So whoever can reach the contract's address can read `/health`. ADR 0006 point 65 says that a client cannot learn from the bank which accounts exist. So no health check names an account, a corporate customer, a payment or a credential. What is said for each feed is in the host's telemetry, which goes to the bank's own viewer (R29).
- **A gauge that read the store when it is collected would read it as often as the exporter is set to**, which is the viewer's set-up and not the bank's choice. So the two gauges of a feed are recorded by the work that changes them, at the end of each run of intake, and the two of the backend are worked out from what the watch holds in memory.
- **The times were already there.** `channels.Feed` holds `StoppedSince` (CH2) and `LastAgreedCheckAt` (CH3 R26), and `payments.PaymentState`, `payments.ReturnDebit` and `payments.ClearingBooking` each hold a `Since`. So the reports of R28 and R32 need no column, and the only script of CH7 is the table of credentials.
- **What waits for a moment is not waiting work.** An instruction is `received` for as long as its request takes, and a clearing booking is `settling` from the cut-off of its window to its booking, in the same tick. A check that counted every such row would flicker. So `payments:waiting` counts what has been so for longer than a limit (R31).
- **`Contract.Tests` passes with the contract change in the tree, as it is.** All of its 424 tests pass, and the one that needs a bank that is already running is skipped, as always (CH3 R35). The description is ahead of the code, which CH1 R28 allows, and no test names a version or counts an example (CH4 R55, CH6 R41). One proof of CH1's checks puts `security: [{standIn: []}]` on a made-up operation and expects a failure that names the operation. It names the scheme by its old key, and it still passes: what it proves is that an operation has no `security` of its own. R40 gives it the new key, so that it does not hold on to a name that is gone.

## Rules

The words of CH1 to CH6 and CH9 hold here: a contract path, the frame, the route table, a problem; a run, a tick, the operator frame, an operator's name; the caller, the bank under test, the test backend, the reference consumer; an instruction, completion; clearing, a clearing booking, a request id; a recall, a return debit; the backend watch. Words added or changed below.

- A **credential** is the record of R6: what the bank keeps of one secret that it issued to a corporate customer.
- The **secret** of a credential is the text that a client presents (R8). The bank keeps its **hash** and not the secret.
- A credential is **live** until it is **withdrawn** (R17). A withdrawn credential is never live again.
- The **credential check** is what the frame does first with every request to a contract path (R10).
- The **caller** of a request is the corporate customer that the request's credential belongs to (R11). From CH7 on every request with a good credential has one.
- **Waiting work** is an instruction, a recall or a clearing booking that the backend has not answered for (R30). It **waits too long** when it has waited longer than the limit of R31.

### The contract change

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **Version `0.6.0`.** The contract change of this spec is three things in `docs/contracts/`: the description at `0.6.0`, the entry `0.6.0` of the changelog, and `0.6.0` under "Described" in the table of versions. It has no example: it adds no route, no field and no error kind, and changes no shape. It is a minor version. Below `1.0.0` it may break a client, and it does: a secret of the stand-in is no longer taken. From `1.0.0` on, a change in how a credential is presented that a client has to act on needs a new major version (ADR 0006 point 17). | ADR 0006 points 11 to 17 and 62 | Contract tests (CH1 R1 to R12) |
| R2 | **How a credential is presented.** The description declares one security scheme, `credential`, of the type `http` with the scheme `bearer`, once, for all routes. The scheme `standIn` goes. A client sends the header `Authorization`, whose value is the scheme `Bearer`, one space and the secret. Nothing else presents a credential: no query parameter, no field, no other header, and nothing of the TLS handshake. | ADR 0006 points 61, 62 and 64; CH1 R6 | Contract tests |
| R3 | **The secret, as the contract has it,** is a string of at most 200 characters, each a letter, a digit, or one of `-`, `.`, `_` and `~`. It is opaque: a client keeps it as it got it, and never parses or builds one. The greatest length does not grow inside a major version. What is in a secret is the bank's business, and may change without a new version, within those characters and that length (ADR 0006 point 18). | ADR 0006 points 18, 23 and 62 | Contract tests |
| R4 | **What the description says in prose.** The section "Credentials" of the description's introduction holds what no schema can express: the bank issues a credential to one corporate customer, once, outside the contract; the bank knows the corporate customer from the credential alone; a credential does not expire, and is good until the bank withdraws it; a withdrawn credential gets `unauthenticated`, as one that was never issued does, and the cases look the same; a corporate customer may have a second credential, to replace the first, and both are good until the first is withdrawn; another credential of the same corporate customer changes nothing that a client holds; a credential is never part of a URL or of a body; and outside a single machine the bank is reached over TLS only. Each but the last is kept by a contract test. | ADR 0006 points 4, 41 and 63 to 66; ADR 0005 point 42 | Contract tests; review for TLS, which is CO1's |
| R5 | **What does not change.** The status and the kind of a request with no good credential are those of `0.1.0`: `401`, `unauthenticated`, with the header `WWW-Authenticate: Bearer`. `unknownAccount` is still what an account of another corporate customer gets. No route, no field and no other error changes. | ADR 0006 points 43 and 65; CH1 R19; CH3 R17 | Contract tests |

### The credential

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R6 | **A credential** is one row of the channel store: its credential id, the corporate customer it belongs to, the hash of its secret, the request id it was issued under, who issued it and when, and, once it is withdrawn, who withdrew it and when. It belongs to one corporate customer for good. It is never removed. It changes once, when it is withdrawn, and never after. | ADR 0005 points 1 and 2; ADR 0006 point 66; ADR 0007 point 38 | The database; tests |
| R7 | **The credential id** is 32 hexadecimal digits in lower case, made from 16 bytes of the operating system's random number generator when the credential is issued, as an entry id is made (CH2 R30). It is not a secret: it may be in a log entry, in a trace and in a response of an operator route. It names the credential to an operator. No route of the outward contract takes one or gives one. | ADR 0005 point 6; ADR 0007 point 26 | Tests |
| R8 | **The secret** is the credential id, a point, and 43 characters: 32 bytes of the operating system's random number generator, written in the base 64 alphabet for URLs with no padding (RFC 4648, section 5). It is 76 characters long, within R3. The bank makes it when the credential is issued, and nobody gives the bank a secret. The bank keeps the SHA-256 of its 76 characters, one byte each, and never the secret itself: once the response that issues it has been written, nothing in the bank can give it again. No secret, and no part of one beyond the credential id, is in git, in a record, in a log entry, in a trace, in a metric or in an error. One response holds one, once (R20). Making a secret, reading a text as one, and hashing it are domain code of `Channels`. | ADR 0006 points 41 and 62; ADR 0007 points 21 and 26 | Tests |
| R9 | **At most two live.** A corporate customer has at most two live credentials: the one that its system presents and, while that one is being replaced, the next. Each credential has a slot, 1 or 2, and a unique key over the live credentials of one corporate customer and their slots keeps it so. A withdrawn credential holds no slot, so its slot is free for the next. | [../overview.md](../overview.md), section 4.3; [../README.md](../README.md), "Working with outside systems", rule 5 | The database; tests |

### The credential check

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R10 | **The credential comes first, and is read from the store.** A request to a contract path has a good credential when all of these hold, which the frame looks at in this order. (1) It has exactly one `Authorization` header, whose value is the scheme `Bearer`, compared without regard to letter case, one space and a text. (2) The text has the form of R8: 76 characters, of which the first 32 are hexadecimal digits in lower case, the next is a point, and the last 43 are of the base 64 alphabet for URLs. (3) The store has a credential with that id. (4) The SHA-256 of the text is the hash that the row holds, compared in a time that does not depend on where the two differ. (5) The credential is live. A request that fails any of the five is answered `401`, `unauthenticated`, with the header `WWW-Authenticate: Bearer` and no `detail`, and the five answers are the same: the same status, kind, title and headers. A request that fails (1) or (2) is answered with no read of the store. For (3) to (5) the frame reads one row, by its primary key, in one statement and with no lock. All of it is decided before the path is matched and before a byte of the body is read: a request with no good credential learns nothing else, not whether the path is a route. This is in place of the stand-in's part of CH1 R19. | ADR 0006 points 45 and 61 to 65; CH1 R15 and R19 | Tests; contract tests |
| R11 | **Whose credential.** The caller of a request is the corporate customer of its credential's row. The frame hands the route the caller's corporate customer id, in place of the name of a stand-in credential. Every good credential has a caller: a credential is issued only for a corporate customer that is there (R15), and neither is ever removed. So the case "the caller is nobody" of CH3 R17 goes, and `unknownAccount` has three cases: the account has no feed, the feed is given to nobody, the feed is given to another corporate customer than the caller. This is in place of CH3 R11, and changes CH3 R13 and R17. | ADR 0006 points 63 and 65; ADR 0005 point 3; CH3 R11, R13 and R17 | Tests; contract tests |
| R12 | **No memory of a check.** The frame reads the store for every request. It keeps no credential, no hash and no outcome from one request to the next. So a credential is good from the commit of the transaction that issued it, and is refused from the commit of the one that withdrew it, in every `bank-api` that runs, with nothing to wait for and nothing to tell a host. The cost is one read by primary key for each request. | ADR 0006 point 66; ADR 0001 point 25 | Tests |
| R13 | **A check that cannot be made.** When the read of R10 fails, the request is answered by CH1 R22: `500`, `internalError`, with no `detail`, and the fault is logged. It is never answered `unauthenticated`: the bank does not call a credential bad that it could not check. No route is called, and nothing of the request is read. | ADR 0006 points 42 and 43; CH1 R22 | Tests |
| R14 | **What is logged and traced.** For a request with a good credential, the frame sets two tags on the span of the request: `mybank.corporate_customer.id` and `mybank.credential.id`. So the viewer shows which credential a corporate customer's system presents. For a text that passes (1) to (3) of R10 and fails (4) or (5), the frame logs one entry of level `Warning`, with the credential id, its corporate customer id, and which of the two it was: a wrong secret, or a withdrawn credential. For a request that fails (1), (2) or (3) it logs nothing of its own: anyone can send one. The use cases of R15 and R17 each log one entry of level `Information` when they write: the credential id, the corporate customer id and the operator's name. No entry and no tag holds the text that a request presented, or any part of it beyond the credential id. | ADR 0006 point 41; ADR 0007 points 21 and 39; SK3 R9 | Tests |

### Issuing, replacing and withdrawing

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R15 | **Issuing.** `Channels` has a use case that is given a corporate customer id, a request id and the operator's name, and reads the system time from the `TimeProvider`. In one transaction of the `channels` module schema it answers the first of these that holds, and writes only for the last. **Already issued**: a credential was issued under the request id, for this corporate customer; it gives that credential's id. **Request id reused**: one was issued under the request id for another corporate customer; one entry of level `Warning` is logged. **Unknown corporate customer**: no corporate customer has the id. **Two live**: the corporate customer has two live credentials. **Issued**: it makes a credential id and a secret (R7, R8), writes the row of R6 with the free slot, and gives the credential id and the secret. It takes no lock of its own: the two unique keys of the table decide between two requests at once. A request whose row a unique key refuses begins again from its first read, and then finds what the other wrote. So of two requests at once with one request id, one writes and the other is answered as a repeat; and of two at once for one corporate customer that has one slot free, one writes and the other is answered two live. A request that is answered with a no writes nothing and uses up no request id. Text that is no id of CH3 R7, or no request id of CH5 R8, is refused before anything is read. The use case asks no backend. | ADR 0006 point 66; ADR 0007 points 23, 29, 31, 32 and 38; ADR 0002 point 38; CH5 R8 | The database; tests |
| R16 | **A repeat does not give the secret again.** The answer "already issued" holds the credential id and no secret: the bank has only the hash (R8). So the request is harmless to repeat, in that no second credential is made, and it is not answered twice alike. An operator who did not get the secret withdraws that credential (R17) and issues another, under a new request id. This is the one place where ADR 0007 point 31 is not kept to the letter, and the ADR is amended. | ADR 0007 points 29 and 31 | Tests |
| R17 | **Withdrawing.** `Channels` has a use case that is given a credential id and the operator's name. In one transaction of the `channels` module schema it answers one of three. **Withdrawn**: the credential is live; it writes the system time and the operator's name to the row, which frees its slot. **Already withdrawn**: it changes nothing, and the first time and name stay. **Unknown credential**: no credential has the id. The request names a state, so a repeat is harmless by what it asks for, and it has no request id. The update names only a live credential, so nothing writes the two columns a second time. A corporate customer's last live credential may be withdrawn: that is how the bank shuts a corporate customer's system out. The corporate customer, its accounts, its feeds and its instructions stay as they are, and a new credential opens them again. Text that is no credential id of R7 is refused before anything is read. | ADR 0006 point 66; ADR 0007 points 3, 23, 31 and 38 | Tests |
| R18 | **Replacing** is no operation of its own. An operator issues a second credential, gives its secret to the corporate customer's people, and withdraws the first when the client presents the second, which the trace of a request shows (R14). Between the two steps both are good, and both have the same caller. Nothing that a client holds changes: a cursor names a feed and not a credential (CH3 R18); an instruction id is unique for the corporate customer, so an instruction sent again under the second credential gets the answer it got under the first, and the same id with other content gets `instructionIdReused` (ADR 0005 point 42); an entry id and a payment id are the stores' own. | ADR 0006 point 66; ADR 0005 points 39 and 42 | Contract tests |
| R19 | **Reading the credentials of a corporate customer.** `Channels` has a use case that is given a corporate customer id and reads, in one statement and with no lock, every credential of that corporate customer, live or withdrawn, the oldest first: its credential id, who issued it and when, and who withdrew it and when, or neither. It gives no secret and no hash. For an id that no corporate customer has it answers **unknown corporate customer**. | ADR 0007 points 9, 26 and 30 | Tests |
| R20 | **Three operator routes**, in the table of `Channels` (CH2 R61). `POST /operator/channels/corporate-customers/{corporateCustomerId}/credentials` calls the use case of R15, and has a request id. `GET` of the same path calls that of R19. `POST /operator/channels/withdrawn-credentials` calls that of R17. Each is given the operator's name by the operator frame, does nothing but call its use case, and answers as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a no. The result of the first route, when it is "issued", holds the secret: it is the one response of the bank that holds a secret, and it holds it once. The operator frame logs no body (CH2 R60), so the secret is in no log entry. Every operator may call the three (ADR 0007 point 19). `docs/operator-routes.md` gets a row and a `curl` request for each, in the commit that adds the routes (CH2 R63). | ADR 0007 points 7, 9, 19, 22 to 26, 29 to 32, 39, 41, 46 and 48 | Tests |

### The stand-in goes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R21 | **No stand-in credential.** Nothing reads `Channels:StandInCredentials`. The check of its form at the start of `bank-api` goes (CH1 R20), and with it the entry of level `Warning` that said the host has none. A value that is still set under that name is read by nothing and opens nothing. A `bank-api` whose store holds no credential starts, says nothing about it, and answers every request to a contract path `unauthenticated`: a host does not read the table of credentials at its start. | ADR 0006 point 62; CH1 R19 and R20 | Tests |
| R22 | **The two sets stay apart** (ADR 0007 point 17), by where they are kept. The frame of the outward contract knows the credentials of the store and no other. The operator frame knows the operator credentials of the host's configuration and no other (CH2 R56). So an operator's secret opens no route of the outward contract, and a corporate customer's secret opens no operator route. Nothing compares the two sets at a host's start: the check "one secret in both sets" of CH1 R20 and CH2 R56 goes, since the bank makes one set itself and keeps no secret of it. Operator credentials stay configuration (ADR 0007 point 20). | ADR 0007 points 15 to 17 and 20; CH2 R56 | Tests |

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R23 | **The script.** `database/schema/0009_credentials.sql`, owned by `Channels`, creates `channels.Credential`, with the unique key of R9 and a unique key over the request id. It changes no other table and no row. The `DbContext` of `Channels` maps the table. | ADR 0002 points 14 to 17 and 22; ADR 0005 point 2 | Script tests (SK2 R31 to R39; CH2 R12 and R13) |
| R24 | **Never removed, by rights.** The script denies `DELETE` on `channels.Credential` to `channels_module`. The module login can issue a credential and withdraw one, and can never remove one. A check of the table lets the two columns of a withdrawal be both empty or both filled. | ADR 0002 point 13; ADR 0007 point 38 | The database; tests |

### What the bank reports of its backend

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R25 | **The watch keeps two times more.** Beside the last business date and whether its last question was answered (CH9 R27), the backend watch keeps the system time at which its last answered question was answered, and the system time at which the first question of the present run of unanswered questions ended. The second is empty while the last question was answered. Both are read through the `TimeProvider`, are kept in memory, are those of this host since its start, and decide nothing. This adds to CH9 R27. | ADR 0003 points 4 and 41; CH roadmap, item CH7 | Tests |
| R26 | **The health check `channels:backend`** gets two fields of its own beside `businessDate`. `answeredDateTime` is the first time of R25, and is left out until a question has been answered. `unreachableSinceDateTime` is the second, and is there only while the check is `degraded` and a question has ended. Each is an instant in UTC, as `yyyy-MM-ddTHH:mm:ssZ`, cut down to the second and never rounded up (CH3 R25). The status of the check is as CH9 R28 has it. This adds to CH9 R28. | ADR 0003 point 41; ADR 0006 point 54; CH9 R28 | Tests |
| R27 | **Telemetry of the backend.** The meter `MyBank.Channels` gets two gauges, in each host that has a backend. `mybank.channels.backend.reachable` is 1 when the watch's last question was answered and 0 when it was not, and has no value until a question has ended. `mybank.channels.backend.last_answer.age` is the whole seconds from the last answered question to the moment it is read, and has no value until a question has been answered. The entry of level `Information` that the watch logs when a question is answered again (CH9 R29) says since when the backend had given no answer. This adds to CH9 R29. | ADR 0003 point 41; CH2 R46; CH9 R29 | Tests |

### What the bank reports of its feeds

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R28 | **The health check `channels:feeds`** gets four fields of its own. `feeds` is the number of live feeds: a withdrawn feed is in none of the four ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R27). `stopped` is the number of those that are stopped. `unchecked` is the number of those that have had no backend balance check that agreed. `oldestCheckedDateTime` is the earliest of the feeds' last checks that agreed (CH3 R26), in the form of R26, and is left out when no feed has had one. A number is written as text, in digits. The check reads them in one statement. A fifth, `heldBusinessDate`, is the date of the jump at which the bank is held, and is left out when it is held at none ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R33). A sixth, `inAnotherBackend`, is the number of live feeds that are in another backend than the host's, and is left out in a host with no backend ([CO2](co2-the-change-of-backend.md) R20). Its status is as CH2 R47 has it: a feed that is behind changes no status. The check names no account, no reason and no corporate customer: `/health` asks for no credential. This adds to CH2 R47. | ADR 0005 points 30 and 35, and "What is left open"; ADR 0006 point 65; CH2 R47 | Tests |
| R29 | **Each feed, in telemetry.** The meter `MyBank.Channels` gets two gauges, each with the account number of a feed as the attribute `account`. `mybank.channels.feed.stopped` is 1 while the feed is stopped and 0 while it is not. `mybank.channels.feed.last_agreed_check.age` is the whole seconds from the feed's last check that agreed to the end of the run, and has no value for a feed that has had none. Intake records both at the end of each run for a feed, however the run ended, from what the feed's row holds after the run's last transaction. So they are reported by `bank-worker`, and a feed that is behind shows as an age that grows from run to run. Between two runs a gauge keeps the value of the run before. For a withdrawn feed neither has a value, from the next tick on ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R27), and neither has one for a feed that is in another backend than the host's ([CO2](co2-the-change-of-backend.md) R4). A host that runs no intake reports neither: `bank-api`, and a `bank-worker` with no backend (CH2 R49). | ADR 0005, "What is left open"; CH2 R46; CH roadmap, item CH7 | Tests |

### What the bank reports of waiting work

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R30 | **Waiting work** is of three kinds, and each has the system time since which it is so. An **instruction**, of either kind, whose state is `received` (CH4 R23). A **recall** whose return debit is `asking` (CH6 R14). A **clearing booking** that is `settling` (CH5 R16). A return instruction that is `received` counts as an instruction, and its return debit is not counted again. A clearing booking that is `waiting` is not waiting work: it waits for a settlement window, which an operator asks for. Nor is one that is `refused`: it has ended ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R13 and R15). | CH4 R23 and R24; CH5 R16; CH6 R14 and R27 | Tests |
| R31 | **The limit.** Waiting work waits too long when it has been so for longer than `Payments:Waiting:Limit`: a time span as .NET reads one, from 1 second to 1 day, in the configuration of both hosts, and five minutes when the configuration gives none. A value outside that form is a problem that names the variable, and with a problem a host does not start, as CH2 R50 says. Five minutes is several ticks of completion and of clearing: what has waited that long was asked for more than once. | CH4 R24; CH5 R14; SK3 R13 | Tests |
| R32 | **The health check `payments:waiting`.** A host that composes the store of `Payments` has one more check in `/health`, after the checks of `Channels`. It reads the `payments` module schema and nothing else, and the system time from the `TimeProvider`. It is `healthy` when no waiting work waits too long, `degraded` when some does, and `unhealthy` when the store did not answer within 5 seconds. It has four fields of its own. `instructions`, `recalls` and `clearingBookings` are the numbers of each kind that wait too long, as text, in digits. `waitingSinceDateTime` is the earliest time since which any of them is so, in the form of R26, and is left out when there is none. It names no payment, no account and no corporate customer. `degraded` leaves `/health` at `200` (CH2 R47): what waits is the work of some accounts, and the host does its work for every other. | CH4, CH5 and CH6, "What these rules do not see"; CH2 R47; SK3 R7 | Tests |
| R33 | **Nothing else changes for waiting work.** Completion and clearing go on as they do, log what they log (CH4 R24 and R25; CH5 R16), and give nothing up. No waiting work is ended by a time, by an operator or by this check. A refusal of the backend ends a clearing booking from CH10 on, as it ends an instruction and a recall ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R13). CH7 adds no metric for it. | CH4 R24; CH5 R16; ADR 0005 point 48 | Review |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R34 | **Composing.** `bank-api` composes the credential check over the channel store, and the three use cases of R15, R17 and R19, and hands the operator frame the table of `Channels` with the three routes of R20. `bank-worker` composes none of them: it serves no route. Both hosts compose the checks of R26, R28 and R32, and each reads `Payments:Waiting:Limit`. `bank-worker` composes intake with the gauges of R29. Each host that has a backend composes the watch with the gauges of R27. No host reads `Channels:StandInCredentials`. | ADR 0001 points 5 and 23 to 25; ADR 0007 points 43 and 45; CH2 R48 | Architecture test (SK1 R7); tests |
| R35 | **The order of the checks** in `/health` is: the three of SK3 R8; `channels:feeds`; `channels:backend`, in a host that has a backend; `payments:waiting`. This adds to SK3 R7 and to its wire shape. | SK3 R7 | Tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R36 | **The frame's own tests give the frame their credentials.** The frame asks one thing of what checks a credential: given the value of the `Authorization` headers, who is the caller, or nobody. `Channels.Tests` gives the frame an answer of its own for that, as it gives it a route table of its own (CH1 R25), so that the tests of CH1's frame need no database. The credential check of R10 is tested against a database, as every use case that reaches one is (ADR 0001 point 15). | CH1 R25; ADR 0001 point 15 | Tests |
| R37 | **The bank under test issues its credentials.** A contract test makes its corporate customers and then issues each a credential, through the operator routes, at the operator listener. No credential is configuration of the bank under test, and none is written to the database by a test. The bank under test no longer has a good credential with no corporate customer behind it: there is none to have. This changes CH1 R27, and CH3 R29 and R31. | CH3 R29 to R31; ADR 0006 point 67 | Contract tests |
| R38 | **The reference consumer can be given another secret.** It is given a secret when it is made, and may be given another while it lives. It goes on from the cursor it has, and holds every answer it held. It refuses, which fails the test, what it refused before, whichever secret a response came under. | CH3 R34; CH4 R53; ADR 0005 point 58 | Contract tests |
| R39 | **The run against a bank that is already running** (CH3 R35) is unchanged but for what `MYBANK_TEST_BANK_CREDENTIAL` holds: the secret of a credential that an operator issued. | CH3 R35 | Contract tests; by hand |
| R40 | **The proof that named the scheme.** The proof of CH1's check "a `security` on the operation is a failure" puts the scheme `standIn` on a made-up operation. It puts `credential` there instead. No check changes, and no rule of CH1 but its test. | CH1 R6 and R12 | Contract tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R41 | **The local run.** The AppHost makes no stand-in credential and gives `bank-api` none: the parameter `stand-in-credential-local` goes. It still gives `bank-api` the operator listener and the operator credential `local` (CH2 R64). A person lets a client in with four requests of `docs/operator-routes.md`: a corporate customer, a feed, the account given, and a credential issued, whose secret the person keeps. A reset of the bank's database takes the credentials with it, and one is issued again. This changes CH1 R30 and CH3 R38. | CH1 R30; CH2 R64; CH3 R38; ADR 0005 point 56 | By hand |
| R42 | **Documents.** The root `README.md` says: how a client presents a credential; the four steps by which an operator lets a client in, and that the secret is shown once; how a credential is replaced and withdrawn; that `Channels__StandInCredentials__<name>` is gone; the setting of R31; what `channels:backend`, `channels:feeds` and `payments:waiting` now show, and that none names an account; the gauges of R27 and R29; and how `MYBANK_TEST_BANK_CREDENTIAL` is now filled. `docs/operator-routes.md` gets what R20 says. The documents in the table at the end of this spec are changed when it says. | CH roadmap, section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **A secret that was read on its way.** Whoever holds a secret is the corporate customer, to the bank, until an operator withdraws the credential. Locally the contract is served over plain HTTP on the loopback interface. On the VPS it is served over TLS, which is CO1's to build and to check from outside.
- **A secret in an operator's terminal.** The response that issues a credential is read by a person, at a terminal, through SSH on the VPS (ADR 0007 point 13). What the terminal keeps of it is not the bank's to see. The person hands the secret on by a way that this repository does not describe.
- **How often a wrong credential is tried.** No limit is kept (ADR 0006 point 44). A secret of 256 random bits is not found by trying. A text with a known credential id and a wrong secret logs a warning each time (R14), which is a way to fill a log.
- **How long a check takes.** A text of another form is answered with no read, an unknown id after one read, and a wrong secret after one read and one comparison. That a client cannot tell them apart by the time they take is not promised and not tested. It learns nothing that the form of a secret does not already say, and a credential id is not a secret.
- **A credential that nobody presents.** The store does not hold when a credential was last presented. An operator who wants to know whether the first credential is still in use looks at the traces (R14), which are only as lasting as the viewer keeps them.
- **A corporate customer with no live credential.** Nothing warns. Its system gets `unauthenticated` until one is issued.
- **Who an operator gives a secret to.** The bank records which operator issued a credential, for which corporate customer. Whether the secret reached that corporate customer's people is theirs and the operator's to know.
- **A withdrawal while a request is being answered.** A request whose credential was read a moment before the withdrawal committed is answered. The next one is not.
- **A row changed by hand.** A hand in the database that empties the two columns of a withdrawal makes a credential live again. The module login can do so by its rights, and no code of the bank does (R17).
- **A host that has just started.** The two times of R25 are of one host since its start. A host that started a minute ago, beside a backend that has been out of reach for a day, says "since a minute ago". The two hosts may say different times.
- **A feed in a host with no intake.** The gauges of R29 come from runs. With no backend there are no runs, and no gauge. `channels:feeds` still reads the store and says how many feeds are stopped.
- **Intake that is stuck.** The age of R29 grows only when a run ends. While `bank-worker` is stopped, or a run hangs, both gauges keep what the last run gave them, and look well. `/health` shows it: `oldestCheckedDateTime` of `channels:feeds` (R28) is read from the store at each request, by both hosts, and stands still.
- **Which work waits, and why.** `payments:waiting` gives numbers and one time. Which instruction, recall or booking it is, and what the backend said, is in the warnings that completion and clearing log at each tick (CH4 R24; CH5 R16).
- **Work that will never be answered.** A closed account, or a refusal that the adapter has no rule for, leaves work waiting for good (CH4, CH5 and CH6, "What these rules do not see"). The check then stays `degraded` until a person puts the cause right in the backend. Nothing gives the work up.
- **Whether anybody looks.** Nothing is sent to anyone (CH2 R46). The health checks and the gauges are read by whoever reads them, until CO1 puts a viewer on the VPS.

## Domain types

In `Channels`, in the namespace `Domain`. They are given values and give values back, and reach no database and no clock (ADR 0001 point 14).

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The credential id | Text | The form of R7. Text in another form makes none. |
| Making a secret | 16 bytes and 32 bytes, which the caller drew at random | The credential id, the secret of R8, and its hash. |
| Reading a secret | Text | The credential id and the hash of the text, or "no secret" when the text has not the form of R8. Reading what was made gives the id and the hash that making gave. |
| Comparing two hashes | Two hashes | Whether they are equal, in a time that does not depend on where they differ. |
| The picture of the backend | Whether the last question was answered, the time of the last answer or none, the time since which there is no answer or none, and the moment of reading | The fields of R26 and the values of R27. |

`Payments` gets no domain type: whether work waits too long (R31) is decided in the one statement that counts it, so that no more than the numbers is read. Work that has waited exactly the limit does not wait too long.

The use cases that reach the database are not domain code: the credential check, issuing, withdrawing, reading the credentials, and the reads of the two health checks. Each is tested against a database (ADR 0001 point 15).

## Tables

`0009_credentials.sql` creates one table in `channels`. All text is matched exactly, in the binary collation. No column has a default.

### `channels.Credential`

One row for each credential that the bank has issued. Never removed (R24). It changes once, when it is withdrawn.

| Column | Type | Null | Holds |
|---|---|---|---|
| `CredentialId` | `nvarchar(35)` | No | The credential id (R7). The primary key, `PK_Credential`. |
| `CorporateCustomerId` | `nvarchar(35)` | No | The corporate customer that the credential belongs to. `FK_Credential_CorporateCustomer`. |
| `Slot` | `tinyint` | No | 1 or 2 (R9). `CK_Credential_Slot`. |
| `SecretHash` | `binary(32)` | No | The SHA-256 of the secret (R8). |
| `RequestId` | `nvarchar(35)` | No | The request id that the credential was issued under (R15). `UQ_Credential_RequestId`. |
| `IssuedAt` | `datetimeoffset` | No | The system time at which the row was written. It decides nothing. |
| `IssuedBy` | `nvarchar(35)` | No | The name of the operator who issued it (ADR 0007 point 38). |
| `WithdrawnAt` | `datetimeoffset` | Yes | The system time at which it was withdrawn. Null while it is live. It is compared with no clock: a credential is withdrawn when the column is filled. |
| `WithdrawnBy` | `nvarchar(35)` | Yes | The name of the operator who withdrew it. `CK_Credential_Withdrawn` lets the two be both null or both filled. |

`IX_Credential_Live` is unique over `CorporateCustomerId` and `Slot`, among the rows whose `WithdrawnAt` is null: the key of R9. `IX_Credential_CorporateCustomerId` is over `CorporateCustomerId` and `IssuedAt`, for the read of R19.

### The script

```sql
-- owner: Channels
-- The credentials of corporate customers: an id, the hash of a secret, and who issued and withdrew each (CH7).

CREATE TABLE channels.Credential
(
    CredentialId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CorporateCustomerId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Slot tinyint NOT NULL,
    SecretHash binary(32) NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    IssuedAt datetimeoffset NOT NULL,
    IssuedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    WithdrawnAt datetimeoffset NULL,
    WithdrawnBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT PK_Credential PRIMARY KEY (CredentialId),
    CONSTRAINT FK_Credential_CorporateCustomer FOREIGN KEY (CorporateCustomerId)
        REFERENCES channels.CorporateCustomer (CorporateCustomerId),
    CONSTRAINT UQ_Credential_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_Credential_Slot CHECK (Slot IN (1, 2)),
    CONSTRAINT CK_Credential_Texts CHECK (
        DATALENGTH(CredentialId) > 0 AND DATALENGTH(RequestId) > 0 AND DATALENGTH(IssuedBy) > 0),
    CONSTRAINT CK_Credential_Withdrawn CHECK (
        (WithdrawnAt IS NULL AND WithdrawnBy IS NULL)
        OR (WithdrawnAt IS NOT NULL AND WithdrawnBy IS NOT NULL AND DATALENGTH(WithdrawnBy) > 0))
);

CREATE UNIQUE INDEX IX_Credential_Live
    ON channels.Credential (CorporateCustomerId, Slot)
    WHERE WithdrawnAt IS NULL;

CREATE INDEX IX_Credential_CorporateCustomerId ON channels.Credential (CorporateCustomerId, IssuedAt);

DENY DELETE ON channels.Credential TO channels_module;
```

The script was not run while this spec was written. Its filtered index is over a table that the same batch creates, as that of `0008_inward_payment_returns.sql` is, so it needs no `GO` line. Step 5 of "Behaviour commits" runs it first.

## Routes and wire shapes

### The outward contract

The contract is in [../contracts/v1/openapi.yaml](../contracts/v1/openapi.yaml), and that file is the source of truth. This section says what version `0.6.0` changes.

No route, no field and no error kind is added or changed. A request presents its credential as before:

```
GET /v1/accounts/99-0001-0000002-000/entries
  Authorization: Bearer 3f9c2a7b1e4d48a6b0c5d2e8f7a19b34.Zk3vQ8mN1xT5rB7yW2cJ9dH4gL6pS0aF_uE-iOqXw1M
```

| A request to a contract path | Status | Kind | Extra header |
|---|---|---|---|
| With no `Authorization` header, with two, or with another scheme than `Bearer` | `401` | `unauthenticated` | `WWW-Authenticate: Bearer` |
| With a text that has not the form of a secret | `401` | `unauthenticated` | `WWW-Authenticate: Bearer` |
| With a secret that the bank did not issue | `401` | `unauthenticated` | `WWW-Authenticate: Bearer` |
| With the secret of a withdrawn credential | `401` | `unauthenticated` | `WWW-Authenticate: Bearer` |
| With a good credential, for an account that its corporate customer may not use | `404` | `unknownAccount` | |
| With a credential that the bank could not check | `500` | `internalError` | |

The first four bodies are the same but for the `traceId`. The description's security scheme:

```yaml
security:
  - credential: []
components:
  securitySchemes:
    credential:
      type: http
      scheme: bearer
```

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes".

**Issuing a credential.**

```
POST /operator/channels/corporate-customers/harbour-traders/credentials
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "requestId": "2026-12-23-credential-1" }
```

| Field | Holds |
|---|---|
| `corporateCustomerId`, in the path | The corporate customer id, in the form of CH3 R7. |
| `requestId` | A string that must be there: the request id, in the form of CH5 R8. |

| The use case answers | The route answers |
|---|---|
| Issued | `200`, `{ "outcome": "issued", "credentialId": "3f9c2a7b1e4d48a6b0c5d2e8f7a19b34", "secret": "3f9c2a7b1e4d48a6b0c5d2e8f7a19b34.Zk3vQ8mN1xT5rB7yW2cJ9dH4gL6pS0aF_uE-iOqXw1M" }`. The secret is given here and never again. |
| Already issued | `200`, `{ "outcome": "alreadyIssued", "credentialId": "3f9c2a7b1e4d48a6b0c5d2e8f7a19b34" }`. No secret. |
| Unknown corporate customer | `200`, `{ "outcome": "unknownCorporateCustomer" }` |
| Two live | `200`, `{ "outcome": "twoLive" }`. One is withdrawn first. |
| Request id reused | `409`, `requestIdReused` |
| Text that is no id of CH3 R7, or no request id | `400`, `invalidRequest`, with a `detail` that names what was wrong |
| "Try again later" (CH2 R9) | `503`, `unavailable` |

**Reading the credentials of a corporate customer.**

```
GET /operator/channels/corporate-customers/harbour-traders/credentials
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "credentials": [
    {
      "credentialId": "8a1d5c0e7b2f4936a4e1c7d9b6f02e58",
      "issuedBy": "local",
      "issuedDateTime": "2026-12-23T01:02:03Z",
      "withdrawnBy": "local",
      "withdrawnDateTime": "2026-12-23T04:05:06Z"
    },
    {
      "credentialId": "3f9c2a7b1e4d48a6b0c5d2e8f7a19b34",
      "issuedBy": "local",
      "issuedDateTime": "2026-12-23T04:00:00Z"
    }
  ]
}
```

| Field | Holds |
|---|---|
| `credentials` | Every credential of the corporate customer, the oldest first. Empty when it has none. |
| `credentialId` | The credential id. |
| `issuedBy`, `issuedDateTime` | The operator's name, and the instant, as ADR 0006 point 54 writes one. |
| `withdrawnBy`, `withdrawnDateTime` | Both are left out while the credential is live. |

| The use case answers | The route answers |
|---|---|
| The credentials | `200`, as above |
| Unknown corporate customer | `200`, `{ "outcome": "unknownCorporateCustomer" }` |
| Text in the path that is no id of CH3 R7 | `400`, `invalidRequest`, with a `detail` that names it |

**Withdrawing a credential.**

```
POST /operator/channels/withdrawn-credentials
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "credentialId": "8a1d5c0e7b2f4936a4e1c7d9b6f02e58" }
```

| Field | Holds |
|---|---|
| `credentialId` | A string that must be there: the credential id, in the form of R7. |

| The use case answers | The route answers |
|---|---|
| Withdrawn | `200`, `{ "outcome": "withdrawn" }` |
| Already withdrawn | `200`, `{ "outcome": "alreadyWithdrawn" }` |
| Unknown credential | `200`, `{ "outcome": "unknownCredential" }` |
| Text that is no credential id | `400`, `invalidRequest`, with a `detail` that names the field |
| "Try again later" (CH2 R9) | `503`, `unavailable` |

So an operator lets a client in with four requests: a corporate customer, a feed and the account given (CH3), and a credential issued. An operator replaces a credential with two: a second one issued, and the first withdrawn.

### The health checks

Not part of the outward contract (SK3, "Routes and wire shapes"). A `bank-worker` with a backend, in which one feed of six is stopped and one instruction has waited for seven minutes:

```json
{
  "status": "degraded",
  "checks": [
    { "name": "database:core", "status": "healthy" },
    { "name": "database:channels", "status": "healthy" },
    { "name": "database:payments", "status": "healthy" },
    { "name": "channels:feeds", "status": "degraded", "feeds": "6", "stopped": "1", "unchecked": "0", "oldestCheckedDateTime": "2026-12-23T01:02:03Z", "inAnotherBackend": "0" },
    { "name": "channels:backend", "status": "healthy", "backend": "fineract", "businessDate": "2026-12-07", "answeredDateTime": "2026-12-23T03:10:00Z" },
    { "name": "payments:waiting", "status": "degraded", "instructions": "1", "recalls": "0", "clearingBookings": "0", "waitingSinceDateTime": "2026-12-23T03:03:41Z" }
  ]
}
```

| The watch | `channels:backend` | Its fields, beside `backend`, which is always there |
|---|---|---|
| No question has ended yet | `degraded` | None. |
| Its last question was answered | `healthy` | `businessDate`, `answeredDateTime`. |
| Its last question was not answered, after one that was | `degraded` | `businessDate` and `answeredDateTime`, both of the last answer, and `unreachableSinceDateTime`. |
| No question has been answered since the host started | `degraded` | `unreachableSinceDateTime`. |
| The host has no backend | The check is not there | |

| Field | Check | Holds |
|---|---|---|
| `answeredDateTime` | `channels:backend` | When the backend last answered the watch of this host (R26). |
| `unreachableSinceDateTime` | `channels:backend` | Since when it has not (R26). |
| `feeds`, `stopped`, `unchecked` | `channels:feeds` | Numbers of feeds (R28). |
| `oldestCheckedDateTime` | `channels:feeds` | The earliest of the feeds' last checks that agreed (R28). |
| `heldBusinessDate` | `channels:feeds` | The date of the jump at which the bank is held (R28). |
| `inAnotherBackend` | `channels:feeds` | How many live feeds are in another backend than the host's ([CO2](co2-the-change-of-backend.md) R20). |
| `backend` | `channels:backend` | The name of the host's backend ([CO2](co2-the-change-of-backend.md) R20). |
| `instructions`, `recalls`, `clearingBookings` | `payments:waiting` | Numbers of waiting work that waits too long (R32). |
| `waitingSinceDateTime` | `payments:waiting` | Since when the oldest of it waits (R32). |

### Telemetry

| Gauge, of the meter `MyBank.Channels` | Attribute | Value | Reported by |
|---|---|---|---|
| `mybank.channels.backend.reachable` | | 1 or 0 (R27) | Each host that has a backend |
| `mybank.channels.backend.last_answer.age` | | Whole seconds (R27) | Each host that has a backend |
| `mybank.channels.feed.stopped` | `account` | 1 or 0 (R29) | `bank-worker` |
| `mybank.channels.feed.last_agreed_check.age` | `account` | Whole seconds (R29) | `bank-worker` |

| Tag on the span of a request to a contract path | Holds |
|---|---|
| `mybank.corporate_customer.id` | The caller's corporate customer id (R14). |
| `mybank.credential.id` | The credential id (R14). |

### Configuration

What CH7 adds to both hosts:

| Name | As an environment variable | Holds | When absent |
|---|---|---|---|
| `Payments:Waiting:Limit` | `Payments__Waiting__Limit` | How long waiting work may wait before `payments:waiting` counts it (R31). | `00:05:00` |

What CH7 takes away:

| Name | Was | Now |
|---|---|---|
| `Channels:StandInCredentials:<name>` | The secret of a stand-in credential (CH1 R20). | Read by nothing (R21). |

`MYBANK_TEST_BANK_CREDENTIAL` (CH3 R35) holds the secret of a credential that an operator issued.

### What the first consumer needs, and what meets it

For the needs in [../consumers/mywealth.md](../consumers/mywealth.md) that this item meets. Nothing here is built for that consumer: each row is a rule that holds for every client.

| Need | Met by | Left to its adapter |
|---|---|---|
| One credential per connection, issued by the bank and held in its configuration (section 2, rule 8). | A credential, issued by an operator for the corporate customer (R15), and its secret, given once. | To hold a secret of up to 200 characters, and to send it as `Authorization: Bearer`, where it sent a key in a header of its own. |
| A wrong credential is told apart from an unknown account and from a bank that cannot answer now (section 6). | `401`, `unauthenticated`; `404`, `unknownAccount`; `5xx` (R5, R13). | |
| A person must act on a wrong credential. | `unauthenticated` is a `4xx`: the same request gets it until the credential is put right (ADR 0006 point 42). A credential is replaced with no gap: both are good until the first is withdrawn (R18). | To take a new secret in its configuration. |

## Test list

Tests are in these projects.

- `Channels.Tests`: the domain types; the credential check, issuing, withdrawing and reading, against a database; the three operator routes; the frame with credentials that the test gives it (R36); the backend watch and the two health checks of `Channels`; and the gauges of intake.
- `Payments.Tests`: waiting work and the health check `payments:waiting`, against a database, with the test's `TimeProvider`.
- `SchemaApplicator.Tests`: the script, by the script tests.
- `ServiceDefaults.Tests`: nothing new. A check's own fields are written since CH9.
- `Hosts.Tests`: what a host composes, and a host that does not start.
- `Contract.Tests`: the contract's files, and the contract tests of a credential.

### R1 to R5 The contract's files

In `Contract.Tests`, with no bank:

- The real files pass every check of CH1 R1 to R11.
- The description has the security scheme `credential`, of the type `http` with the scheme `bearer`, and no scheme `standIn`. `security` at the top names `credential` and nothing else.
- The description has the three operations it had: a credential adds none. The test counts no operation, so a later version may add one ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R29).
- The proof of R40: a `security` with `credential` on a made-up operation is a failure that names the operation.

### R7, R8 The credential id and the secret

- A secret made from 16 and 32 given bytes is 76 characters: 32 hexadecimal digits in lower case, a point, and 43 characters of the base 64 alphabet for URLs, with no `=`. Its first 32 characters are the credential id.
- Made twice from the same bytes, it is the same. Made from other bytes, it is another.
- Reading what was made gives the credential id and the hash that making gave. The hash is the SHA-256 of the 76 characters.
- Each of these is "no secret": the empty text; 75 characters; 77; a capital letter among the first 32; a comma where the point is; a `+`, a `/` or a `=` among the last 43; a space at the start.
- Two hashes that differ in the first byte, and two that differ in the last, are not equal. Two equal ones are.
- Every character of a secret is one that R3 allows, and 76 is not above 200.

### R6, R9, R23, R24 The table and its rights

In `Channels.Tests`, against a database that the carried set built, as the module login:

- A credential is inserted, and is read back with each column as it was written.
- A delete of a credential is refused.
- An update that fills `WithdrawnAt` and `WithdrawnBy` succeeds. One that fills `WithdrawnAt` alone is refused by the check.
- A credential with the slot 3 is refused. One for a corporate customer that is not there is refused.
- Two live credentials of one corporate customer with the slots 1 and 2 are taken. A third live one, with either slot, is refused by the unique key. After the first is withdrawn, a new one with the slot 1 is taken.
- Two credentials with one request id are refused.
- The script tests pass on the carried set with `0009_credentials.sql` in it, and the model of `Channels` maps the table as the database has it (CH2 R13).

### R10 to R13 The credential check

In `Channels.Tests`, against a database with a corporate customer `harbour-traders` and one live credential of it. Each case is a request to a made-up route of the frame.

- With `Authorization: Bearer` and the secret: the route is called, and is given `harbour-traders` as the caller.
- `bearer` and `BEARER` are good.
- Each of these answers `401`, `unauthenticated`, with `WWW-Authenticate: Bearer`, both headers of CH1 R17 and no `detail`, and the route is not called: no `Authorization` header; two of them, the first good; the scheme `Basic`; `Bearer` with nothing after it; the secret with its last character changed; the secret with a character of its credential id changed; a secret of the right form that was never issued; the secret with a space and a character after it; the secret of a withdrawn credential.
- The bodies of those answers are the same but for the `traceId`.
- **No read for a text of another form.** With a store that counts its reads: a text of 75 characters is answered with no read, and a text of the right form with one.
- **The credential comes first.** With no good credential, each of these answers `401` and nothing else: a path that is no route; a method that the path has not; a route that throws, which was not called; and a `POST` with a body of ten megabytes, of which no byte was read.
- **No memory.** A request with the secret is good. The credential is withdrawn. The next request with the secret answers `401`. A second credential is issued, and its secret is good at the next request, with no host started again.
- **A second `bank-api`.** With two frames over one database, a credential that was withdrawn through one is refused by the other at its next request.
- **Two live credentials** of one corporate customer are both good, and each gives the same caller.
- **A check that cannot be made.** With a store whose read throws: the request answers `500`, `internalError`, with no `detail` and no `WWW-Authenticate`; the route is not called; and the log has one entry of level `Error`.

### R14 What is logged and traced

- A request with a good credential: the span of the request has the two tags, with the corporate customer id and the credential id. The log has no entry of the check.
- A secret with its last character changed: one entry of level `Warning`, with the credential id and `harbour-traders`, that says the secret is wrong.
- The secret of a withdrawn credential: one entry of level `Warning` that says the credential is withdrawn.
- A text of another form, and a secret that was never issued: no entry.
- No entry and no tag in any test above holds the 43 characters after the point of a secret that was presented or issued.

### R15, R16 Issuing

In `Channels.Tests`, against a database, with the test's `TimeProvider`:

- **Issued.** For `harbour-traders`, with the request id `r-1` and the operator `local`: the answer has a credential id and a secret of R8. The row has the corporate customer, the slot 1, the hash of the secret, `r-1`, `local` and the test's time, and no withdrawal. The secret is good at the frame.
- **A second one** under `r-2` gets the slot 2, another credential id and another secret.
- **Two live.** A third, under `r-3`: `twoLive`, and no row is written. `r-3` is not used up: after the first is withdrawn, `r-3` issues.
- **Already issued.** `r-1` again, for `harbour-traders`: the answer has the credential id of the first and no secret, and the table has the rows it had.
- **Already issued, after a withdrawal.** The credential of `r-1` is withdrawn, and `r-1` is sent again: `alreadyIssued`, with the same credential id. No new credential is made.
- **Request id reused.** `r-1` for another corporate customer: "request id reused", one entry of level `Warning`, and no row.
- **Unknown corporate customer.** No row, and the request id is not used up.
- **Two at once with one request id.** One answers issued and the other already issued, with one credential id between them. One row.
- **Two at once for one corporate customer that has one live credential**, with two request ids. One answers issued and the other two live.
- **Two at once for one corporate customer that has none**, with two request ids. Both answer issued, with the slots 1 and 2.
- **The form.** A corporate customer id with a capital letter, and a request id of 36 characters, are refused before anything is read.
- **The log.** One entry of level `Information` for each credential issued, with the credential id, the corporate customer id and `local`. No entry holds the secret.

### R17 to R19 Withdrawing, replacing and reading

- **Withdrawn.** The row gets the test's time and the operator's name. The secret is refused at the frame.
- **Already withdrawn.** A second request, at a later time and by another operator: `alreadyWithdrawn`, and the row holds the first time and the first name.
- **Unknown credential.** For an id of the right form that no credential has.
- **The last one.** A corporate customer's only credential is withdrawn. The corporate customer and its accounts are as they were, and a new credential is issued for it.
- **Replacing.** With one live credential: a second is issued, both are good, the first is withdrawn, the second is good and the first is not. A third is then issued, into the slot of the first.
- **Reading.** For a corporate customer with one withdrawn credential and one live: both, the oldest first, the first with who withdrew it and when, the second with neither. For a corporate customer with none: an empty list. For an id that no corporate customer has: unknown corporate customer. No answer holds a hash.

### R20 The operator routes

In `Channels.Tests`, through the operator frame:

- `POST .../corporate-customers/harbour-traders/credentials` with `{ "requestId": "r-1" }` answers `200`, with `outcome` `issued`, a `credentialId` and a `secret`. The same again answers `alreadyIssued`, with the `credentialId` and no `secret`.
- It answers `unknownCorporateCustomer`, `twoLive`, and `409`, `requestIdReused`, as the table of "Routes and wire shapes" says.
- A body with no `requestId`, one with a field `secret`, and a path with `Harbour` in it, answer `400`, `invalidRequest`.
- `GET` of the same path answers `found` with the fields of "Routes and wire shapes", and no `withdrawnDateTime` for a live credential. It has no member named `secret` or `secretHash`.
- `POST .../withdrawn-credentials` answers `withdrawn`, then `alreadyWithdrawn`, and `unknownCredential` for an id that no credential has. A `credentialId` of 31 characters answers `400`.
- **The log of the operator frame** has one entry for each request above, with the operator's name, and none holds a body: the secret of the first answer is in no entry.
- With no operator credential, each of the three answers `401`.
- The test of CH2 R61 passes: the three routes are under `/operator/channels/`, and `docs/operator-routes.md` has a row for each.

### R21, R22 The stand-in goes

In `Hosts.Tests`, for `bank-api`:

- With `Channels__StandInCredentials__local` set to a secret of 32 letters: the host starts, what it wrote has no warning about stand-in credentials, and a request with that secret answers `401`.
- With the same variable set to three letters: the host starts. Nothing reads it.
- With an empty table of credentials the host starts, and `GET /v1/accounts` answers `401`.
- **The two sets.** The secret of the operator credential, sent to a contract path, answers `401`. The secret of an issued credential, sent to an operator path at the operator listener, answers `401`. The secret of an issued credential, sent to a contract path, does not.
- With one text configured as an operator credential and nothing else, the host starts: there is no second set to compare with.

### R36 The frame, with credentials of the test's own

- The tests of CH1's frame, of CH3's and of CH4's pass with a frame that is given the test's answer to "who is the caller": a text that the test names is good and has the caller the test names, and every other is not.
- They open no database for the credential.

### R25 to R27 The backend

In `Channels.Tests`, with the canned backend and the test's `TimeProvider`:

- **Before the first question has ended:** `degraded`, and no field.
- **Answered** at a time T1: `healthy`, with `businessDate` and `answeredDateTime` T1. `mybank.channels.backend.reachable` reads 1. Thirty seconds later, `mybank.channels.backend.last_answer.age` reads 30.
- **Unreachable**, at T2: `degraded`, with `answeredDateTime` T1 and `unreachableSinceDateTime` T2. The gauge reads 0.
- **Still unreachable**, two questions later: `unreachableSinceDateTime` is still T2, and the age has grown.
- **Back again**, at T3: `healthy`, `answeredDateTime` T3, and no `unreachableSinceDateTime`. The entry of level `Information` names T2.
- **Unreachable from the start:** `unreachableSinceDateTime` is the time at which the first question ended, and there is no `answeredDateTime`. The gauge of the age has no value, and `reachable` reads 0.
- **An exception from the port** counts as a question that was not answered, for both times.
- **A time with a part of a second** is written cut down to the second.
- **No backend.** No check, and no value of either gauge.

In `Hosts.Tests`, for both hosts, with the stand-in and a watch interval of one second:

- `/health` has `channels:backend` with `answeredDateTime`. The stand-in gives no response: the check is `degraded` and has `unreachableSinceDateTime`, and `/health` answers `200`. The stand-in answers again: the field is gone.

### R28, R29 The feeds

In `Channels.Tests`, against a database:

- **No feed:** `healthy`, with `feeds` `0`, `stopped` `0`, `unchecked` `0`, and no `oldestCheckedDateTime`.
- **Three feeds**, of which one has had no check that agreed, and two have, at T1 and at T2 after it: `feeds` `3`, `unchecked` `1`, `oldestCheckedDateTime` T1.
- **One of them stopped:** `degraded`, with `stopped` `1`.
- **A feed whose last check that agreed is a day old, and not stopped:** `healthy`. The time is in the field, and the status does not change.
- The body of the check holds no account number.
- **The gauges.** After a run that agreed, at T1: `mybank.channels.feed.stopped` reads 0 for the account, and the age reads 0. After a run at T1 plus 90 seconds with the canned backend out of reach: the age reads 90. After a run that stopped the feed: `stopped` reads 1. After the run that started it again: 0.
- A feed that has had no check that agreed has a value of `stopped` and none of the age.
- Two feeds give two values of each gauge, each with its own `account`.

In `Hosts.Tests`:

- `/health` of both hosts has `channels:feeds` with the four fields. With the test's OTLP endpoint, `bank-worker` sent the two gauges of a feed, with its account number, and `bank-api` sent neither.

### R30 to R33 Waiting work

In `Payments.Tests`, against a database, with the test's `TimeProvider` and a limit of five minutes:

- **Nothing waits:** `healthy`, with `instructions` `0`, `recalls` `0`, `clearingBookings` `0`, and no `waitingSinceDateTime`.
- **An instruction that is `received` since four minutes:** `healthy`, and `instructions` `0`. Since exactly five: the same. Since five minutes and a second: `degraded`, `instructions` `1`, and `waitingSinceDateTime` is its time.
- **A return instruction that is `received`** counts as one instruction, and not as a recall.
- **A recall whose return debit is `asking`** since six minutes: `recalls` `1`. One whose return debit is `booked` or `refused`: not counted.
- **A clearing booking that is `settling`** since six minutes: `clearingBookings` `1`. One that is `waiting` since a day: not counted.
- **One of each**, since six, seven and eight minutes: `waitingSinceDateTime` is the time of the oldest.
- An instruction that is `accepted`, `rejected`, `sent` or `returned` is never counted.
- The body of the check holds no payment id and no account number.
- **The limit.** No problem: no value; `00:00:01`; `1.00:00:00`. A problem that names the variable: `00:00:00`; `1.00:00:01`; `soon`.

In `Hosts.Tests`:

- `/health` of both hosts has `payments:waiting` as its last check, `healthy`.
- **The backend goes away.** With the stand-in giving no response, a limit of two seconds, and one instruction sent, which is answered `unavailable`: within ten seconds `payments:waiting` is `degraded` in both hosts, with `instructions` `1`, and `/health` answers `200`. The stand-in answers again: within ten seconds the check is `healthy`.
- `Payments__Waiting__Limit` of `soon` exits with `2` and names the variable, for both hosts.

### R34, R35 The hosts

- `bank-worker` answers no operator path, and a contract path with `404` and no body, as before.
- The checks of `/health` are in the order of R35, for a host with a backend and for one without.

### R37, R38 The bank under test, and the reference consumer

In `Contract.Tests`, against made-up banks, for the reference consumer:

- Given a second secret, it sends its next request with it, and with the cursor it had.
- A page under the second secret that repeats an entry id it holds is refused, as before.

### R2 to R5, R10 to R12, R18 A credential, as a client sees it

Contract tests, against the bank under test, for each backend:

- **No credential.** `GET` of the feed route with no `Authorization` header answers `401`, `unauthenticated`, with `WWW-Authenticate: Bearer`.
- **A text of another form**, a secret that was never issued, and a secret with one character changed: each answers the same, and the three bodies and the one above are the same but for the `traceId`.
- **The credential comes first.** With no good credential, a path that is no route, a `POST` to the feed route and a payment instruction that is not JSON each answer `401`.
- **Issued, and good at once.** A credential is issued through the operator route, and the next request with its secret answers `200`.
- **Another corporate customer's account** answers `404`, `unknownAccount`, and so does an account that has no feed. The two bodies are the same but for the `traceId`.
- **Replacing changes nothing that a client holds.** The reference consumer pulls an account to its end under the first credential, and sends a payment instruction that is accepted. A second credential is issued, and the consumer is given its secret. It pulls from the cursor it has and gets the debit entry of its payment, and no entry twice. The same instruction, sent again under the second secret, gets the same answer with the same payment id. The same instruction id with another amount gets `409`, `instructionIdReused`. A pull from the start under the second secret gets the entries it got under the first, each field the same.
- **Both are good until the first is withdrawn.** Between the two steps a request under each secret answers `200`.
- **Withdrawn.** The first credential is withdrawn through the operator route. The next request with its secret answers `401`, with the body of "No credential". The second goes on.
- **The last one withdrawn.** A corporate customer's only credential is withdrawn, and its request answers `401`. A new one is issued: a pull with the cursor that the consumer had goes on from there.
- **A third is refused.** With two live credentials, the operator route answers `twoLive`.
- Every response above passed the check of CH1 R27.

### R39, R41, R42

No automated test of their own, beyond the run of CH3 R35 with a secret that was issued. Shown by hand, once, on a developer's machine with a legacy bank that is the baseline, rebuilt or restored, and running:

1. `dotnet run --project src/AppHost -- --reset --fineract` starts the bank beside the legacy bank. The AppHost asks for no stand-in credential. `curl -i http://localhost:14410/v1/accounts/99-0001-0000002-000/entries` answers `401`.
2. The three `curl` requests of `docs/operator-routes.md` make the corporate customer `local`, start a feed for `99-0001-0000002-000` in `NZD`, and give it the account. The fourth issues a credential, and answers with a `credentialId` and a `secret`.
3. The same fourth request, sent again, answers `alreadyIssued`, with the `credentialId` and no `secret`.
4. The feed request with `-H "Authorization: Bearer <secret>"` answers `200`, with the first page. The dashboard shows the trace of the request, with `mybank.corporate_customer.id` `local` and the credential id.
5. The feed request with one character of the secret changed answers `401`, and the log of `bank-api` has one warning that names the credential id and holds no secret.
6. A second credential is issued under another request id. Both secrets answer `200`. A third request to issue answers `twoLive`. The `GET` request lists the two.
7. The first credential is withdrawn. Its secret answers `401` at the next request, and the second answers `200`. The `GET` request shows who withdrew the first, and when.
8. A payment instruction under the second secret is accepted. `/health` of both hosts, at `14410` and at `14411`, shows `channels:feeds` with `feeds` `1` and `stopped` `0`, `channels:backend` with an `answeredDateTime` of the last minute, and `payments:waiting` `healthy`.
9. `stop`, by the legacy tooling. Within two minutes `channels:backend` is `degraded` in both hosts, with `unreachableSinceDateTime`, and the dashboard shows `mybank.channels.backend.reachable` at 0. A second payment instruction answers `503`, `unavailable`. With `Payments__Waiting__Limit` left at its five minutes, `payments:waiting` is `degraded` after five minutes, with `instructions` `1`. The feed is served as before, and the dashboard shows the age of its last check that agreed growing.
10. `start`. Within two minutes `channels:backend` is `healthy`, the log says since when the backend had given no answer, the instruction has its answer, and `payments:waiting` is `healthy`.
11. `git status` shows no new file, and no file of the repository holds a secret.
12. The legacy bank is no longer the baseline. The way back is `restore` or `rebuild`, and then the AppHost with `--reset` (CH9 R41), after which a credential is issued again (R41).

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/`. What the bank reports comes first, since nothing of it depends on a credential. The credential check comes last of the behaviours: it is the commit after which the description and the code agree.

1. **The backend's two times** (R25 to R27). CH9 R27 to R29 change here. Red, then green.
2. **The feeds in their health check** (R28). CH2 R47 changes here. Red, then green.
3. **Each feed in telemetry** (R29). Red, then green.
4. **Waiting work, and its health check** (R30 to R33, and R34 and R35 for the check and its setting in both hosts). Red, then green.
5. **The table of credentials and its rights** (R6, R9, R23, R24). The red commit has the script without its `DENY` line and without the unique index `IX_Credential_Live`, the model, and the tests of the database, which fail because a delete of a credential succeeds and a third live credential is taken. The green commit adds them.
6. **The credential id and the secret** (R7, R8). Red, then green.
7. **Issuing** (R15, R16). Red, then green.
8. **Withdrawing and reading** (R17, R19, and R18 for the stores). Red, then green.
9. **The three operator routes** (R20, and R34 for `bank-api`). The table, and `docs/operator-routes.md`. Red, then green.
10. **The contract's files** (R1 to R5, R40). No red: the files they read came with this spec, and the proof of R40 passes before the change and after it.
11. **The reference consumer is given another secret** (R38), against made-up banks. Red, then green.
12. **The credential check, and the end of the stand-in** (R10 to R14, R21, R22, R36, R37, and the contract tests). The frame reads the store, `bank-api` composes the check, nothing reads `Channels:StandInCredentials`, the bank under test and the tests of `Hosts.Tests` issue their credentials, and the landed version becomes `0.6.0`, in `Channels` and in `docs/contracts/README.md` (CH1 R16). The red commit has the tests of the check in `Channels.Tests` and the contract tests, which fail on `401`: the frame does not know an issued secret yet. CH1 R19, R20 and R27, CH2 R56, and CH3 R11, R13, R17, R29 and R31 change here.
13. **Wiring: the local run** (R41). The AppHost's parameter goes. CH1 R30 and CH3 R38 change here.
14. **Wiring: how to work** (R39, R42). The root `README.md`, and the twelve steps shown by hand.

Packages used: none that the projects do not have. SHA-256, the random number generator and the comparison in a fixed time are of the base class library.

CH7 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | `docs/contracts/` | The contract change of R1: the description at `0.6.0`, the changelog, and "Described". "Landed" stays `0.5.0`. |
| With this spec | [../glossary.md](../glossary.md) | New rows: "Credential id" and "Waiting work". Changed rows: "Credential", "Stand-in credential", "Channel store", "Corporate customer", "Operator credential", "Backend watch" and "Alert". |
| With this spec | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | Section 7, row 26: what this spec decides. The tracking table. |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| When this spec was accepted | [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), Amendments | Point 62: the mechanism is a secret presented with each request, and the stand-in goes. Points 15 and 17: how a credential is presented is fixed, so the user may declare `1.0.0`. Point 43: what a request gets whose credential could not be checked. Point 66: issuing, replacing and withdrawing, as built. "Alternatives considered" gains OAuth2 client credentials and mutual TLS. |
| When this spec was accepted | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), Amendments | Point 2: what the channel store keeps of a credential. "What is left open": what the bank reports about its feeds, as built. |
| When this spec was accepted | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), Amendments | Point 26: the one response that holds a secret. Point 31: the repeat that cannot be given the first answer. Point 17: the two sets are apart by where they are kept, and nothing compares them at a host's start. Point 39, as first used. |
| When this spec was accepted | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | Point 41: the two times beside the business date in `channels:backend`. |
| When this spec was accepted | [../overview.md](../overview.md) | Section 4.3: the form of a credential is decided. |
| When this spec was accepted | [../consumers/mywealth.md](../consumers/mywealth.md) | Section 8, in what it says of the bank: the row on the credential names the header, the scheme and the greatest length of a secret. |
| When this spec was accepted | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md), [../README.md](../README.md) | Section 7, row 26, section 9 and the tracking table. "Current work". |
| Step 1 | [ch9-the-fineract-adapter-reading.md](ch9-the-fineract-adapter-reading.md), [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md) | CH9 R27 to R29 and "The health check": the two times, the two gauges, and the entry that says since when. SK3, "Routes and wire shapes": the fields of `channels:backend`. |
| Step 2, step 3 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md) | R47: the four fields of `channels:feeds`. R46: the two gauges of a feed. "What these rules do not see": a feed that is far behind is reported. |
| Step 4 | [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md), [ch4-payment-instructions.md](ch4-payment-instructions.md), [ch5-simulated-clearing.md](ch5-simulated-clearing.md), [ch6-return-of-an-inward-payment-and-recalls.md](ch6-return-of-an-inward-payment-and-recalls.md) | SK3 R7 and "Routes and wire shapes": the check `payments:waiting`, and the order of the checks. CH4 R47, and "What these rules do not see" of CH4, CH5 and CH6: a health check now shows work that never gets an answer. |
| Step 9 | [../operator-routes.md](../operator-routes.md) | The three routes of R20, each with its `curl` request, and the fourth step of "Let a client read an account". |
| Step 12 | [ch1-the-frame-of-the-outward-contract.md](ch1-the-frame-of-the-outward-contract.md) | R19: the credential check of R10. R20: the stand-in credentials go. R25: a route is given the caller's corporate customer id. R27: the bank under test issues its credentials. The test list of R19 and R20. |
| Step 12 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md) | R56: an operator credential is compared with no stand-in credential. |
| Step 12 | [ch3-the-statement-feed.md](ch3-the-statement-feed.md) | R11: whose credential, as R11 of this spec has it. R13 and R17: the caller, and the three cases of `unknownAccount`. R29 and R31: how the bank under test gets its credentials. "What these rules do not see": no credential belongs to nobody. |
| Step 12 | [ch4-payment-instructions.md](ch4-payment-instructions.md), [ch6-return-of-an-inward-payment-and-recalls.md](ch6-return-of-an-inward-payment-and-recalls.md) | CH4 R12 and CH6 R9: `unknownAccount` has the three cases of CH3 R17. |
| Step 12 | [../glossary.md](../glossary.md) | "Stand-in credential": the bank no longer has one. |
| Step 12 | `docs/contracts/README.md` | "Landed" is `0.6.0`. |
| Step 13 | [ch1-the-frame-of-the-outward-contract.md](ch1-the-frame-of-the-outward-contract.md), [ch3-the-statement-feed.md](ch3-the-statement-feed.md) | CH1 R30 and CH3 R38: the AppHost makes no credential of a corporate customer. |
| Step 13 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md) | R64: how the secret of the operator credential is made, which it said by pointing at the stand-in credential. |
| Step 14 | Root `README.md` | What R42 lists. |
| When CH7 lands | [../README.md](../README.md), [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | "Current work", and the tracking table. |
