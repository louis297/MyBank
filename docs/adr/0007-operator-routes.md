---
title: Operator routes
status: accepted
language: en
created: 2026-12-21
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/roadmaps/ch-channel-layer.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/pe1-products.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/co2-the-change-of-backend.md
---

# Operator routes

## Context

Some things at the bank are done by the bank's own staff and by nobody else: starting the feed of an account, injecting an inward payment into simulated clearing, issuing a credential, asking for a business date to close in fast-forward. ADR 0001 point 23 lets a spec add an **operator route** to `bank-api` for such a thing, and ADR 0006 point 3 keeps every one of them out of the outward contract. Nothing says more. The CH roadmap found that four of its items need operator routes, and that three later roadmaps will, and asked for one rule before the first is built ([../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md), section 7, row 2).

Eight facts shape the decision:

- **An operator does what no customer may.** An operator route can start a feed for any account and, later, put money into one. Whoever can call it can do that. The outward contract is made to be reached by other systems, in the end from the internet. An operator route must not be reachable the same way.
- **The VPS is treated as production, and the bank is not alone on it** ([../overview.md](../overview.md), sections 4.7 and 4.8). Other systems run on the same machine. A port that only the machine itself can reach is still reachable by them.
- **There is no operator console.** Until one is built, a person calls an operator route by hand, with `curl` ([../overview.md](../overview.md), section 7). A request typed by hand is sent twice: the person is not sure that it went through.
- **The two hosts share only the database** (ADR 0001 point 25). `bank-api` serves HTTP and starts no background work. `bank-worker` does the background work and serves no route. Some of what an operator asks for is `bank-worker`'s to do: a settlement window, the close of a business date.
- **The bank's rules are kept by its modules and by the database**, not by whoever calls. The ledger only appends. Nobody declares a stopped feed sound (ADR 0005 point 31). No business date closes on the real calendar before it is due, whoever asks (ADR 0003 point 26). An operator who could go round such a rule would make it a rule for customers only.
- **The first operator cannot be made through an operator route.** Something has to say who an operator is before any route can be called.
- **Whoever calls an operator route is of this repository**: a person with the root `README.md` open, a test, later a console that is deployed with the bank. No other system is built against these routes, so nothing has to stay compatible from one build to the next.
- **What an operator did has to be findable afterwards.** A feed that should not exist, or a credit that nobody remembers injecting, is otherwise a riddle.

This ADR settles what an operator route is and what it may do; how its path is named; where it is served and who may call it; how it answers; how a repeat is made harmless; how work reaches `bank-worker`; what is kept of what an operator did; which project holds the code; and how a route is described.

It does not settle any one route, its fields or its tables (the spec that adds it); the names of the settings and the local port (CH2, which adds the first route); how the operator's address is reached on the VPS, step by step (CO1); an operator console ([../overview.md](../overview.md), section 7); or the mechanism of a corporate customer's credential (CH7).

## Decision

### What an operator route is

1. An **operator route** is a route of `bank-api` through which the bank's own staff look at the bank or act on it. An **operator** is a person of the bank's staff, or a tool that such a person runs. A corporate customer is never one.
2. An operator route is added by an accepted spec, and by nothing else. The spec says what the route does, to which records, and what a repeat does (point 31).
3. **An operator route is one more caller of a module's use case.** It can do only what the module's rules allow any caller. No operator route updates or deletes an append-only record, sets a serving limit or starts a stopped feed (ADR 0005 points 29 and 31), passes a booking date in (ADR 0003 point 22), or closes a business date that the ledger would not close (ADR 0003 points 26 and 29). No operator route takes SQL, a table's name or a script. What cannot be put right within the rules is put right by a new record, as everywhere else.
4. No route exists in one environment and not in another: a host does the same work under every environment's name (SK3 R11). Where something must not happen on the VPS, a rule that reads the data refuses it, as the calendar mode does for a close in fast-forward (ADR 0003 point 29). It is not refused by leaving a route out of a build or by a setting.
5. No operator route acts on another system. Fineract is run and filled by the legacy tooling, and a consumer is run by its own people. In particular the bank still asks Fineract for bookings and for nothing else (CH roadmap, principle 12).
6. Nothing that a consumer needs is an operator route. A consumer is never given an operator credential (point 17), also not for its own tests: when a consumer's run needs an inward payment, the person who runs the bank injects it.

### Paths and names

7. The path of every operator route begins with `/operator/`, and nothing else in `bank-api` has such a path. The next segment names the module that owns what the route acts on, by the name of its module schema: `/operator/channels/`, `/operator/payments/`, `/operator/core/`. The rest names the thing, in the glossary's words: `/operator/channels/feeds`.
8. A path is written in lower case, with hyphens between words, like a path of the outward contract (ADR 0006 point 30). It carries no version: the caller and the route are of one build (point 47).
9. An operator route uses two methods. `GET` reads and changes nothing. `POST` asks the bank to do something. Nothing is changed or deleted by another method, since nothing an operator made is changed or deleted (point 3).

### The operator listener

10. `bank-api` serves operator routes at an address of their own: the **operator listener**. It is a second address in the host's configuration, apart from the one at which the host serves the outward contract. A host's code names no port for it (SK3 R11).
11. A request is served by where it arrived. On the operator listener: operator routes, and the health checks. On every other address of the host: the outward contract, and the health checks, as before. An operator path on another address gets what any path gets that is nothing there: `404` with no body (SK3 R14). So does a contract path on the operator listener. Neither answer says that the path exists elsewhere.
12. A `bank-api` that is given no operator address serves no operator route. It starts, and says so once in its log. An operator address that is also an address of the outward contract is a configuration that is wrong: the host does not start (SK3 R13).
13. The operator listener speaks plain HTTP, and is never bound to an address that another machine can reach. Locally it listens on the loopback interface, on a port of its own in the local range (SK3 R19). On the VPS it is published to the VPS itself and no further. It is not behind whatever serves the outward contract to consumers. An operator reaches it through SSH, as a package reaches the VPS ([../overview.md](../overview.md), section 4.7). CO1 writes the steps, and checks from outside the VPS that no operator path answers.
14. `bank-worker` serves no operator route, and has no operator listener (ADR 0001 point 23).

### Operator credentials

15. Every operator route needs an **operator credential**. There is no operator route for everyone, on any listener. The listener keeps the internet out. The credential keeps out everything else that can reach the listener, and says who is asking.
16. An operator credential is a name and a secret, and both are configuration of `bank-api`. A request presents the secret in the header `Authorization`, with the scheme `Bearer`. It is checked as CH1 R19 checks a stand-in credential: exactly one such header, the secret compared in a way whose time does not depend on where two secrets differ, and a request to any operator path without a good one answered `unauthenticated` before anything else of it is read. Such a request does not learn whether the path is a route. The name and the secret have the forms of CH1 R20.
17. Operator credentials and the credentials of corporate customers are two sets, with nothing in common. A corporate customer's credential opens no operator route, and an operator credential opens no route of the outward contract. One secret that is configured in both sets is a configuration that is wrong: the host does not start.
18. Each operator has a credential of their own. The name of the credential is the **operator's name**: it is what the bank records of who did something (point 38). A credential is not shared between two people.
19. Every operator may call every operator route. There are no roles and no rights for single routes.
20. Operator credentials stay in configuration, also after CH7 has given corporate customers their mechanism. The first operator cannot be made through a route that only an operator may call. A credential is replaced by changing the configuration and starting the host again. That changes nothing that was recorded under the operator's name.
21. No operator secret is in git, in a log entry, in a response or in a record. With an operator address and no operator credential, the host starts, says so once in its log at level `Warning`, and answers every operator route `unauthenticated`. In the local run the AppHost makes one operator credential, as it makes the stand-in credential (CH1 R30).

### Requests, results and errors

22. An operator route is written the way a route of the outward contract is written, so that the bank has one way to write a route. From ADR 0006 it takes, unchanged: a body is a JSON object in UTF-8 (point 26); a response is a result, with the status `200`, or an error, with a status from `400` to `599` and a problem details body with `status`, `kind`, `title`, `traceId` and perhaps `detail`, and nothing else (points 33 to 39); the status says whether the same request can succeed later (point 42); a field is named by the glossary's term in lowerCamelCase (point 46); an id, a date, an instant, an amount, a text and an enumeration are written as points 50 to 59 say; a field that has no value is left out (point 60); and every response carries `Cache-Control: no-store` (point 31).
23. An answer about the bank's business is a result, also when the answer is no (ADR 0006 point 35). A feed that already exists, an account that cannot cover a recall, a business date that is not due: each is a `200` whose body says so, in a field that the route's spec names. An error means that the bank did not answer.
24. The bank is strict in what it reads here too (ADR 0006 point 24). A request with a field or a query parameter that the route does not know, a value outside its form or a `null` is refused, and nothing is recorded. A hand-typed request with a misspelt field must not be carried out without it.
25. The error kinds that every operator route shares are `invalidRequest` (`400`), `unauthenticated` (`401`), `unknownRoute` (`404`, or `405` with an `Allow` header), `requestIdReused` (`409`, point 31), `internalError` (`500`) and `unavailable` (`503`). They mean what the same words mean in ADR 0006 point 43. A spec adds a kind when its route has a case of its own, with a status that keeps ADR 0006 point 42.
26. An operator may be told what a client may not (ADR 0006 point 41). A response of an operator route may name the backend, any account, a source reference, a booking reference, the reason a feed stopped. It never holds a secret, and nothing of the bank's code: no stack trace, no SQL, no text of an exception. Those are in the log, under the `traceId` of the response.
27. These are not taken from ADR 0006. A response of an operator route carries no contract version. Nothing about an operator route is promised from one build to the next: a path, a field or a kind may change with the spec that changes it. And no rule for clients applies, because there is no client but the bank's own.
28. A request to an operator route is answered at once from what the bank has, or from what the request itself did. It never waits for `bank-worker` (point 34).

### A repeat is harmless

29. Every request to an operator route may be sent again unchanged, without harm. No operator route is added without this.
30. A `GET` changes nothing.
31. A `POST` is made harmless in one of two ways, and its spec says which.
    - **By what it asks for.** The request names a state, not an event: "this account has a feed". When the state is already so, the bank changes nothing and the result says that it was so.
    - **By a request id.** The request asks for an event, which twice would be two: an inward payment, a settlement window. The body carries a **request id** that the operator makes up, in the form of an instruction id (ADR 0006 point 51). The module records the request under it before it acts, as the payments module records an instruction (ADR 0005 point 43). The same request id with the same content gets the first answer, and nothing is done again. With other content it gets the error `requestIdReused`, and the first request is untouched.
32. A request id is unique among the requests of one route. The record of it is kept for as long as what the request made, which for most is for ever: nobody knows when an operator has stopped trying again.

### Work for `bank-worker`

33. What a request can finish itself, it does in the request: a write to its module's schema, and a call through the backend port where its use case makes one (ADR 0002 point 38). `bank-api` answers a payment instruction the same way (ADR 0005 point 48).
34. What is `bank-worker`'s to do by ADR 0001 point 23 is never done in `bank-api`, and `bank-api` never calls `bank-worker` (ADR 0001 point 25). The operator route **records a request**: one row in its module's schema, written in one transaction, with what is asked, the operator's name and the system time. The result says that the request is recorded, and gives the id under which it can be found.
35. The same module takes the request up in `bank-worker`, at its next look. A request is carried out once, however often the row is seen, and its spec says what makes sure of that in the database (ADR 0001 point 26). The module records the outcome: done, or refused with the reason. A refusal by a rule of the module is an outcome, not a fault: a request to close a business date on the real calendar is recorded, taken up and refused.
36. An operator learns the outcome by a `GET` route that reads the request. The route that recorded it does not wait, and nothing is pushed to anyone.
37. A request that is recorded is not taken back. An operator who asked for the wrong thing asks for what puts it right.

### What an operator did

38. A `POST` that changes anything leaves the operator's name and the system time in the bank's records, in the same transaction as the change: on the row it writes, or on a row beside it. The spec that adds the route says where. So the store itself answers "who started this feed, and when".
39. The frame (point 42) logs one entry for every request to an operator route that had a good credential: the operator's name, the method, the path, the status and the `traceId`. It logs no body, since a body may hold an account number or, in CH7, a secret that was just issued. A request without a good credential is logged without a name.
40. There is no audit table of its own beside these two. What an operator changed is in the record that was changed, and what an operator asked is in the log.

### Where the code is

41. The code of an operator route is in the project that owns what the route acts on: `Channels`, `Payments`, or the core project that owns the table. That is where its use case is, and the reading of its request and the writing of its result sit with the use case (ADR 0001 point 13). It is not in `BankApi`: a host holds no business logic (ADR 0001 point 24). It is not domain code.
42. What every operator route passes through is written once: the **operator frame**. It serves the operator listener, checks the credential first, finds the route, turns a fault into `internalError`, writes the errors of point 25 and the header of point 22, and logs the entry of point 39. It is in `Platform`, which uses the ASP.NET Core framework for it. It knows no route and no module.
43. A module gives its operator routes as a table in its public interface: for each, its method, its path and what answers it, as `Channels` gives the routes of the outward contract (CH1 R25). `bank-api` hands the tables of the modules it composes to the operator frame. A module maps no operator route itself, so no operator route can be served outside the frame.
44. A module's table holds only paths under its own segment of point 7. The core projects share the segment `core`.
45. `bank-worker` composes the same modules and maps none of their operator routes.

### How a route is described

46. The description of an operator route is the spec that adds it: under "Routes and wire shapes" the spec gives the method, the path, every field of the request and of the result, the kinds of error of its own, and what a repeat does. An accepted spec is the build contract for the route, as for everything else.
47. There is no OpenAPI document for operator routes, written by hand or generated, and no version. The outward contract has both because its callers are other systems in other repositories. An operator route has neither such callers nor such a need.
48. One note, `docs/operator-routes.md`, lists every operator route that the bank serves: its method and path, what it does in a line, the spec that describes it, and a request that a person can copy and run. It is created by the first spec that adds an operator route, and each later spec adds its routes to it in the same change as the code. A test keeps the list whole: every route of every module's table is in it, and it has no route that no table has.

### Checks and building

49. The operator frame has tests of its own, against routes that the tests make up, as the frame of the outward contract has (CH1): the credential comes first; an unknown path, a wrong method and a fault get their errors; no response holds a secret; the entry of point 39 is logged and holds no body.
50. Tests that start `bank-api` as a process show points 11, 12 and 17 with both listeners up: an operator path on the contract's address and a contract path on the operator listener answer `404` with no body; a stand-in credential opens no operator route; an operator credential opens no contract route; and one secret in both sets stops the host.
51. Every operator route has, with its own spec's tests, a test of what a repeat does (points 29 to 32).
52. A test reads every module's table and fails on a path outside the module's segment (point 44), on a method other than `GET` and `POST` (point 9), and on a difference from the note of point 48.
53. CH2 builds the operator frame, the operator listener, the operator credentials and the note, with the first route: the one that starts a feed. With this ADR these were amended: ADR 0001 points 5, 23 and 24 (what `Platform` holds; the operator listener; where an operator route's code is); ADR 0006 point 3 (the path of an operator route); the glossary; [../overview.md](../overview.md), section 7 (how operator routes are called until there is a console); and [../README.md](../README.md) (the new note in "Layout", and what a spec writes under "Routes and wire shapes"). The CH2 spec was brought into line with this ADR before it was accepted.

## Consequences

What this gives:

- An operator route cannot be reached from where a consumer calls. Two things would both have to fail first: the listener would have to be published, and a secret would have to leak.
- An operator cannot break a rule that binds everyone else. The ledger, the feed and the business date are as safe from the bank's staff as from its customers.
- Every route answers the same way, the outward contract's routes included. Someone who has read ADR 0006 can read an operator route's answer.
- A request typed twice does one thing. A request that got no answer is typed again.
- The store says who did what. A feed has the name of who started it.
- A module keeps its operator routes beside the use cases they call, and `bank-api` stays a place where modules are composed.
- An operator console, when one is built, needs nothing new: it calls these routes with an operator credential, through the operator listener.

What it costs:

- `bank-api` has two listeners, and a deployment has two addresses to place correctly. A mistake in the second one is the kind that this ADR is there to prevent, so CO1 has to check it from outside.
- An operator on the VPS works through SSH, and types a secret into a header.
- Replacing an operator credential is a change of configuration and a restart of `bank-api`.
- Work for `bank-worker` takes two requests: one to ask, one to read the outcome. Until the worker's next look, the answer is "recorded".
- `Platform` now uses ASP.NET Core, and so every project that references `Platform` can name it. Nothing but review keeps a core project from doing more with it than an operator route.
- The list of operator routes is kept by hand, in a note, with a test behind it.
- Nothing about an operator route is stable. A script that someone keeps for their own use breaks when a route changes.

What is left open or is weaker than it looks:

- Every operator may do everything. One leaked operator secret, together with a way onto the VPS, is the whole bank's staff. Roles are added by amendment when there is a second kind of operator.
- An operator's name is the name of a credential in a configuration file. Nothing ties it to a person but the care of whoever writes that file.
- The log entry of point 39 is only as lasting as the log. What has to be known for good is in the records of point 38.
- A route under `/operator/core/` is refused by the calendar mode when it must not run on the VPS (point 4). That holds for a close in fast-forward. A later route that is harmless locally and harmful on the VPS needs its own rule in the data, and its spec has to find one.
- The health checks still ask for no credential and answer on every listener. Whether they move to the operator listener on the VPS is CO1's (SK3, "What these rules do not see").
- Whether the new core's operator routes stay in `Core.Ledger` and `Core.Accounts` or get a core project of their own is decided when the new core has more than one or two (ADR 0001 point 22).
- An operator console is a later candidate. If it is ever deployed apart from the bank, point 47 no longer holds for it, and operator routes need a version.
- A request id is made up by a person. Two people who both choose `1` meet `requestIdReused`. The note of point 48 suggests a form.

## Alternatives considered

- **Operator routes on the contract's listener, kept apart by the credential alone.** One address, and nothing to deploy twice. Every operator route would then be one leaked secret away from the internet, and whatever stands in front of the bank would have to filter by path to add a second barrier. A filter by path is easy to get wrong. Rejected in favour of a listener of its own.
- **A listener of its own and no credential.** Nothing to configure, and no secret to type. On the VPS every other system on the machine could then start a feed or inject a payment, and nothing would say who did. Rejected.
- **A third host for operators.** The strongest separation: another process, another port, nothing shared with the contract. It costs 150 to 250 MB that the VPS does not have ([../overview.md](../overview.md), section 4.8), and it would compose the same modules a third time. Rejected.
- **Operator routes in `bank-worker`**, since much of what an operator asks for is its work. `bank-worker` serves no route (ADR 0001 point 23), and it would then answer requests while it runs EOD. Rejected.
- **A command in place of routes**: a program that composes the modules and runs one operator action, as the migration tool runs and exits. Nothing would listen at all. It would need the module logins and a way to the database from wherever the operator sits, a second composition of the modules outside the hosts, and it could still only reach `bank-worker` by a row. A console would need routes in any case. Rejected.
- **SQL by hand.** It needs no code. It goes round every rule a module keeps, and the module logins make most of it impossible on purpose (ADR 0002 points 9 to 13). Ruled out before this ADR.
- **An operator as a special corporate customer**, with routes under `/v1/` that only its credential opens. One frame and one listener. The outward contract would then describe routes that no consumer may call, and a mistake in one check would hand them to a customer. ADR 0006 point 3 already rules it out. Rejected.
- **All operator routes in one project of their own.** One place to read, and no module but `Channels` would touch HTTP. It would be a project cut by technical layer (ADR 0001 point 13), every use case it calls would have to be public, and it would have to reference the core, the payments module and the channel layer at once. Rejected in favour of the module that owns the use case.
- **Operator routes in `BankApi`.** The host already maps everything. A host holds no business logic (ADR 0001 point 24), and reading a request for a payment is logic. Rejected.
- **The operator frame in `ServiceDefaults`.** It holds what a host does without a module. A module could then not give its table in the frame's own types, since no module references `ServiceDefaults`, and `bank-worker` would carry a frame it never uses. Rejected in favour of `Platform`.
- **An OpenAPI document for operator routes**, by hand like the contract's, or generated from the code. By hand it is a second contract to keep, for callers that are deployed with the routes. Generated, it needs a package in the modules and describes only what the code already says. Rejected for now. A console that is built apart from the bank would change that.
- **A version in the path** (`/operator/v1/`). It promises a stability that nobody needs yet, and a second major version would have nobody to serve. Rejected.
- **A request id on every `POST`.** One rule and no choice for a spec to make. For a request that names a state it adds a record that says nothing the state does not, and a person at a keyboard has one more thing to make up. Rejected in favour of the two ways of point 31.
- **A request that waits for `bank-worker` to finish.** One request and one answer. `bank-api` would hold a request open on work it cannot see, and an answer lost on the way would leave the operator where the two-request way starts. The outward contract never waits either (ADR 0006 point 29). Rejected.
- **`bank-api` doing the work itself when an operator asks**, a settlement window for example. No row and no wait. Work that must not run twice at once is guarded where it runs, in `bank-worker` (ADR 0001 points 23 and 26), and a second place that runs it is a second thing to guard. Rejected.
- **An audit table for every operator request.** Everything in one place, bodies included. It would be a second record of what the changed rows already hold, in a table that needs an owner among the modules, and it would keep the bodies that point 39 leaves out on purpose. Rejected in favour of points 38 and 39.
- **Operators kept in the database**, with a route to add one. Nothing to restart. The first operator would still come from configuration, and a table of secrets is one more thing to protect for a staff of one. Rejected for now.
- **Roles.** One operator may read, another may inject payments. The bank has one kind of operator, and a check that nothing exercises wears away. Rejected for now.

## Amendments

- **2026-12-23, points 25, 31 and 34 to 36, as first used** ([CH5](../features/ch5-simulated-clearing.md) R8, R11, R21, R24 and R25). The first routes with a request id are the three `POST` routes of simulated clearing: an inward payment, an outward payment that comes back, and a settlement window. A request that the bank answers with a no, such as the return of a payment that has not been sent, records nothing and uses up no request id: nothing was done that a repeat could do twice. A request with no content beside its request id, such as the request for a settlement window, never gets `requestIdReused`. The request for a window is the first that records work for `bank-worker`, and its outcome is read by a `GET` route. An inward payment and a return are recorded in the request itself and then wait for a window, so what became of one is read from its window, and neither has a `GET` route of its own. What answers an operator route may give back "request id reused", which the operator frame writes as `409`, `requestIdReused`.
- **2026-12-23, points 23, 33 and 36, as first used** ([CH6](../features/ch6-return-of-an-inward-payment-and-recalls.md) R23 to R25 and R30). The route by which an operator recalls an inward payment is the first whose use case asks a backend in the request. That the account does not hold the money is a result, `notCovered`, and the bank's answer for good. A recall has no `GET` route: the same request, sent again, tells its outcome again. When the backend gives no answer the request gets `unavailable`, the recall stays recorded, and the same request, or `bank-worker`, brings it to its outcome.
- **2026-12-23, points 17, 26, 31 and 39** ([CH7](../features/ch7-credentials-and-what-the-bank-reports.md) R15, R16, R20 and R22). Point 17: the two sets of credentials are apart by where they are kept. A corporate customer's credential is in the channel store, and the bank makes its secret, so a host has nothing to compare at its start, and the check for one secret in both sets goes. Point 26: one response of an operator route holds a secret, once: the one that issues a credential to a corporate customer. Point 31: a repeat of the request that issues is told that the credential was issued, and which one, and is not given the secret again, because the bank keeps only its hash. Nothing is done twice. An operator who lost the answer withdraws that credential and issues another. Point 39, as first used: the secret that was just issued is in the body of that response, and the frame logs no body.
- **2026-12-23, points 3, 31 and 37, as first used** ([CH10](../features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R13, R24, R25, R28 and R34). Point 3: a feed that was started wrongly, and an account that was given to the wrong corporate customer, are put right by a new record, and no old one changes. Only a feed that has never agreed with the backend can be withdrawn, and an operator confirms no business date but the one at which the bank is held. Point 31: a withdrawal names a state that may come again, since the account may have a new feed or be given again. So each has a request id, and a repeat is told what the first was told. To confirm a business date is harmless to repeat by what it asks for. Point 37: an inward payment that an operator injected, and whose credit the backend refuses, is not taken back. Its clearing booking ends, and an operator who wants the payment to arrive injects another.
- **2026-12-24, point 25** ([CH11](../features/ch11-work-that-holds-up-other-work-and-small-corrections.md) R12 to R14). The operator frame says `unknownRoute` where the frame of the outward contract does. A path with an empty segment is no route and is answered `404`, also when the empty segment is made by a `/` at its end. A method in another letter case is not the method and is answered `405`. A path parameter is decoded once.
- **2026-12-24, points 31 and 34 to 36, as first used by the new core** ([CL1](../features/cl1-business-date-and-clock.md) R10 and R19 to R22). A request to close a business date is harmless by what it asks for: it names the business date, there is one request for a date at most, and it has no request id. A request for a date that is not the business date is answered with a no and records nothing. On the real calendar a request is recorded, taken up by EOD and refused with the reason `notDue`, unless the date is due. What became of it is read by a `GET` route for that date.
- **2026-12-24, point 31, as first used by a posting** ([CL3](../features/cl3-the-gl-and-the-posting-engine.md) R25). A GL posting and a GL reversal are harmless to repeat by the posting reference, which does for a posting what a request id does for another event. They take no request id, and there is no record beside the posting. The same reference with other content is a result, `refused` with the reason `referenceUsed`, and not the error `requestIdReused`.
- **2026-12-24, points 22 and 24** ([CL3](../features/cl3-the-gl-and-the-posting-engine.md) R2). A field of a body may be a list. The frame checks that it is one, and the route reads each item as strictly as the frame reads the body.
- **2026-12-24, point 31, as first used by the new core with a request id** ([CL2](../features/cl2-customers-and-accounts.md) R7, R12 and R16). Opening a customer and opening an account ask for an event, since the core issues the number. Each has a request id, which is a column of the row that the request made, with no record beside it. A repeat is told `alreadyOpened` in place of `opened`, with the same number. Other content under the request id is the error `requestIdReused`.
- **2026-12-24, point 23** ([CL7](../features/cl7-postings-to-an-account.md) R21). A refusal of an account posting or of a reversal says which kind its reason is of, in the field `reasonKind`: `business` for a reason of `Core.Accounts`, and `bookkeeping` for a reason of the ledger.
- **2026-12-24, point 31** ([CL7](../features/cl7-postings-to-an-account.md) R21). A credit, a debit and a transfer of an account, and a reversal, are harmless to repeat by the posting reference, as a GL posting is.
- **2026-12-24, point 41** ([CL7](../features/cl7-postings-to-an-account.md) R6 and R21). The route of a reversal is in the table of `Core.Accounts`, where its use case is, though a posting is the ledger's. Its path is the one that the ledger's table had.
- **2026-12-25, point 31** ([CL4](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md) R14). The value date is part of the content by which a route that posts tells a repeat. The same posting reference with another value date is the result `refused`, with `referenceUsed`.
- **2026-12-25, point 31** ([CL5](../features/cl5-holds-account-freezes-and-account-states.md) R22). Placing a hold, placing an account freeze and changing the state of an account are harmless to repeat by a request id, which is a column of the row that the request wrote. Releasing a hold and lifting an account freeze are harmless by what they ask for: each names a state that is reached once and for good.
- **2026-12-25, point 38** ([CL5](../features/cl5-holds-account-freezes-and-account-states.md) R22). Each of the five leaves the operator's name and the system time on the row that it writes.
- **2026-12-25, point 31** ([CL6](../features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R16). A proof run is harmless to repeat by a request id, which is a column of its row. Its request has no other content, so it never gets `requestIdReused`.
- **2026-12-25, point 30** ([CL6](../features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R9 and R14). The trial balance and the comparison are read by `GET`, and change nothing. What a health check reports of them is recorded by a `POST`, the proof run: a health check does not add up every posting line each time it is asked.
- **2026-12-25, point 31** ([PE1](../features/pe1-products.md) R7 and R12). Opening a product is harmless to repeat by what it asks for: it names a state, "the bank has this product". A change of its rates has a request id, which is a column of the row that the request wrote. A later change for the same date replaces an earlier one, so without a request id a late repeat of the change that was wrong would replace the one that put it right.
- **2026-12-25, points 34 to 37, as used by a request for many business dates** ([PE3](../features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R8 and R17). In fast-forward a close request may name a business date after the current one. It is one row, which names the last date, and EOD carries it out as one run for each date up to it. What became of it is read for the date that it names, and a date that closed on the way has no request. It is not taken back: a request for a year closes a year.
- **2026-12-25, points 31 and 32** ([PE3](../features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R19 and R20). The request ids that begin with `EOD-` are EOD's. The route of a proof run refuses one with `invalidRequest`, so no operator's proof run stands under the request id that a run will use.
- **2027-01-03, point 3, a route that sets an intake position** ([CO2](../features/co2-the-change-of-backend.md) R11 and R27). The route of a carry-over calls a use case that gives each live feed another backend and another intake position. The operator names the two backends and nothing else: the position is the one that the new backend's adapter gave, and the use case refuses the whole when one condition fails. It writes a record for each feed, with the operator's name. It sets no serving limit, starts no stopped feed and appends no entry.
- **2027-01-03, points 28 and 30, a read that asks the port** ([CO2](../features/co2-the-change-of-backend.md) R13 and R27). The check of a carry-over is a `GET` and changes nothing, and it may ask the backend port, as the carry-over itself does: for the business date, and for the activity of each feed's account. It is answered within the request, from what the backend gave, and waits for no work of `bank-worker`.
- **2027-01-03, point 31** ([CO2](../features/co2-the-change-of-backend.md) R12). A carry-over is harmless to repeat by what it asks for: no live feed is in the one backend, and those that were are in the other. It has no request id.
