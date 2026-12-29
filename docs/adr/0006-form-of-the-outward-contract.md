---
title: Form of the outward contract
status: accepted
language: en
created: 2026-12-17
updated: 2026-12-30
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/consumers/mywealth.md
  - docs/roadmaps/README.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/contracts/README.md
  - docs/adr/0007-operator-routes.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
---

# Form of the outward contract

## Context

The outward contract is what a corporate customer's system sees of the bank: the routes of the channel layer and the shapes that travel on them. It is the one part of the bank that code in other repositories is written against. It stays when the core behind the channel layer is replaced (ADR 0001, Context).

Three things were agreed before this ADR (see [../overview.md](../overview.md), sections 4.3 and 5). The contract is JSON over HTTP, with field names and meanings taken from ISO 20022, and a consumer only pulls. It is written first, in `docs/contracts/`, with a version, and it is kept by contract tests that run against every backend. And an error is always told apart from an empty result: when the bank cannot answer, it returns an error, never an empty page, and it never moves a cursor.

Earlier ADRs left questions to this one: how a date is written (ADR 0003 point 19); which error a refused amount gets, how an amount and its currency are grouped, and how a negative balance is written (ADR 0004 points 17 and 35, and its Consequences); the form and greatest length of an id (ADR 0005 point 7); and the errors for a stopped feed, an unknown cursor and an instruction id used twice (ADR 0005 points 34, 40 and 46).

Seven facts shape the decision:

- **A consumer is written once, somewhere else.** Its adapter for this bank is in its own repository, is changed rarely, and cannot be seen from here. The bank changes the contract first and a consumer adapts afterwards (rules 1 and 7 of "Working with outside systems" in [../README.md](../README.md)). So a change is safe only when a client that knows nothing of it goes on working.
- **A consumer can stop for good on one thing it cannot read.** The first consumer refuses a whole page when one entry in it is malformed, and stays at its cursor ([../consumers/mywealth.md](../consumers/mywealth.md), section 3). The bank cannot change an entry that is in the store (ADR 0005 point 13). So a shape that a connected client cannot read is not a fault that the next release puts right.
- **A consumer knows only the response.** It comes on a timer. On a failure it stores nothing and comes again. It has to tell from one response whether it holds a result, and whether sending the same request again can help. It reads an empty page as "nothing happened". Between it and the bank there may be a proxy that answers in its own words.
- **The backend changes and the contract must not show it.** The same contract tests run against every backend, and a change of backend is invisible in everything a consumer holds (ADR 0005 point 51).
- **The contract is built item by item, and then added to for years.** CH1 to CH8 each add to it, and later connections are added to the channel layer. While it is first being built, no consumer is connected.
- **ISO 20022 defines messages, not a feed.** It gives names and meanings for an entry, a value date, an end-to-end id, a return reason. It has no cursor, no balance as at a cursor, and no customer-to-bank message for the return of an inward payment ([../overview.md](../overview.md), section 4.3). Its XML tags are abbreviations.
- **The credential's mechanism is not chosen yet.** That is for CH7. The contract is written first, in CH1.

This ADR settles the format of the contract's description and the layout of `docs/contracts/`; the contract version, where it appears, which changes break a client, and how long an old version is served; what a client must tolerate and what the bank refuses; the conventions of HTTP; what a result is and what an error is; the shape of an error, the error kinds, and which are worth sending again; how fields are named and what they take from ISO 20022; how ids, cursors, dates, amounts, text, enumerations and absent values are written; how authentication appears; and how the contract tests keep all of it.

It does not settle any route, any list of fields, or the shape and size of a page (CH1, CH3, CH4, CH6); the mechanism of a credential (CH7); how an account is named on the wire (CH1); the reasons of a rejection (CH4); the text of an amount (ADR 0004 point 34); what a feed, a cursor and an idempotency record are (ADR 0005); the end-of-day statement as camt.053 XML, which is a document of another kind (CH8); operator routes (CH5); how each backend's test set-up is built (CH1, CH2, MG1); or the base URL and where TLS ends (CO1).

## Decision

### The contract description

1. The outward contract of one major version is described by one OpenAPI document: the **contract description**. It is written in OpenAPI 3.1, as YAML. It is one file and refers to no other file, so that a consumer can take it whole.
2. The description is written by hand, and it is written first. It is not generated from code, and no code is generated from it. The wire types in `Channels` are written by hand too. The contract tests keep the two in step (points 67 and 68).
3. The description covers every route of the outward contract and nothing else. Every route of the outward contract has a path that begins with `/v<major>/`, and nothing else in `bank-api` has such a path. Operator routes (ADR 0001 point 23) and health checks are outside it and are not described.
4. The description says what each field means, not only its type: the ISO 20022 element it is taken from (point 47), its form, its limits, and whether it is always present. A rule that a schema cannot express, such as "the same cursor always leads to the same entries", is written in the description's text and kept by a contract test.
5. The description names no host. A consumer is given a base URL as configuration (rule 4 of "Working with outside systems").
6. Beside the description there are **contract examples**: files that each hold one request body or one response body. Each is valid under the description. A consumer that wants fixed responses for its own tests copies them (rule 2 of "Working with outside systems").
7. The description has no `status`. A version of it becomes a build contract when the spec that brought it is accepted (point 14).

### Layout of `docs/contracts/`

8. Each major version has a folder of its own:

   ```
   docs/contracts/
   ├── README.md          the major versions, the version each is at, and how to read the rest
   └── v1/
       ├── openapi.yaml   the contract description of major version 1
       ├── CHANGELOG.md   one entry for each version of this major version, newest first
       └── examples/      the contract examples, one JSON file each, grouped by route
   ```

   CH1 fixes how an example file is named.
9. The two Markdown files carry the front matter of [../README.md](../README.md), with the status `note`. `docs/contracts/README.md` lists, for each major version that is served, the version that is described and the version that has landed (point 14).
10. The folder holds each major version as it is now. Earlier versions are not kept as copies: git has them, and a version is found by the commit that added its entry to the changelog. When a major version is no longer served, its folder is deleted.

### The contract version

11. The **contract version** has three numbers, `MAJOR.MINOR.PATCH`:

    | Number | Moves when |
    |---|---|
    | `MAJOR` | A breaking change is made (point 17). |
    | `MINOR` | Something is added that a client need not notice (point 16). |
    | `PATCH` | The description or an example is corrected or made clearer, and nothing on the wire changes. |

12. The version appears in four places:
    - The major version is the first part of the path of every route: `/v1/`.
    - The full version is the `info.version` of the description.
    - Every version has an entry in the changelog, which names the item that brought it.
    - Every response that the bank writes carries the full version in a header. CH1 names the header.

    It appears in no body. A client states only the major version, by the path it calls.
13. A minor version replaces the one before it. The bank serves one version of each major version: the latest that has landed.
14. A contract change belongs to one spec. It is written in the same change as the spec and is accepted with it: the description, its examples, the new version and the changelog entry. So the description may be ahead of the code while an item is being built. A version is **described** when it is in the description, and has **landed** when its spec has landed.
15. The contract starts at version `0.1.0`, and its path is `/v1/` from the start. Below `1.0.0` any change may break, and points 16 to 22 do not bind. Version `1.0.0` is declared by the user: before a real consumer is given a credential, and not before CH7 has fixed how a credential is presented (point 62).

### What may change

16. These changes are **compatible**. They need a new minor version, and a client that follows point 23 goes on working:
    - a new route;
    - a new field or parameter in a request, which may be left out and then means what its absence meant before;
    - a new field in a response;
    - a new value in an open enumeration (point 59), and a new error kind (point 44);
    - a request accepted that was refused before: a limit on a request made wider;
    - a promise about a response made stronger: a shorter greatest length, or a field that may be absent becoming always present.
17. Any other change to the wire is a **breaking change** and needs a new major version. In particular:
    - a route, a field, a parameter or an enumeration value removed or renamed;
    - the type, the form or the meaning of a field changed. A change of meaning breaks even when no shape changes: an amount in another unit, a date that counts from another day, a balance that counts something else;
    - a new field or parameter that a request must have, or a request refused that was accepted before;
    - a promise about a response made weaker: a longer greatest length, a field that was always present becoming absent, a new value in a closed enumeration;
    - a case that had one status or error kind getting another, or a result where there was an error;
    - a change in how a credential is presented that a client has to act on.
18. These are not part of the contract, and may change without a new version: the form of an opaque value (a cursor, an entry id, a payment id) within its stated characters and greatest length; the text of an error; the order of the fields of an object; white space; a response header that the description does not have; how fast the bank answers.
19. When the code and a described version disagree, the description is right and the code is changed. The description is changed instead only when it was wrong about what the bank has always served, and then it is a patch.
20. **What a client holds is good under every major version.** An entry id, a cursor, a payment id and the answer to an instruction id are the same whichever major version is asked. A client that moves to a new major version goes on from the cursor it has, and a resend still finds its idempotency record. So a new major version can change how a feed is written. It cannot change what the feed is (ADR 0005 points 13 and 38).
21. A new major version is served beside the one before it. The earlier one is served until every consumer document says that its consumer has moved and the user decides to remove it. There is no fixed period. At most two major versions are served at once. A request for a major version that is not served gets the error `unknownRoute`.
22. Inside a major version, a route or a field that is to go is marked as deprecated in the description, with what replaces it. It is served unchanged until that major version is removed.

### What a client tolerates and what the bank refuses

23. The description states the rules for a client. They are part of the contract, and point 16 relies on them. A client:
    - ignores a field or a header in a response that it does not know;
    - does with an unknown value of an open enumeration what the description says for that field (point 59), and with an unknown error kind what the status says (point 42);
    - relies on no order of fields and on no text of an error;
    - keeps an opaque value as it got it and sends it back unchanged. It never parses or builds a cursor or an id;
    - treats anything that is not a result as a failure (point 38).
24. The bank is strict in what it reads. It refuses a request that has a field or a query parameter it does not know, a value outside its form, or a `null` (point 60). It ignores request headers it does not know: anything on the way may add one. A field that the bank does not know may be one that a newer client relies on. If the bank skipped it in silence, it could make a payment other than the one that was asked for.
25. The bank is exact in what it writes. It writes only fields that the description has, each in its stated form. The contract tests fail on anything else (point 67).

### HTTP

26. A body is JSON in UTF-8. A result has the media type `application/json`, and an error has `application/problem+json`. The top level of a body is always an object. A list is a member of an object, so that the object can gain fields.
27. The contract uses two methods. `GET` reads and changes nothing. `POST` gives the bank an instruction. No route changes or deletes what a client has sent or has been given.
28. **Every request may be sent again unchanged, without harm.** A `GET` changes nothing. The body of a `POST` carries an id from the client that makes it idempotent: the instruction id (ADR 0005 points 42 to 46). No route is added without this.
29. **A consumer only pulls.** No route takes an address at which to call a client, and no response promises a later call. A request is answered at once from what the bank has. It never waits for something to happen.
30. A path is written in lower case, with hyphens between words. A query parameter is written like a field (point 46).
31. No response may be kept by anything on the way. Every response carries `Cache-Control: no-store`.
32. Nothing in a response shows which backend is behind the bank: no field, no header, no text of an error. The contract tests expect the same answers of every backend.

### Results and errors

33. Every response that the bank writes is a **result** or an **error**. A result has the status `200` and the body that the description gives for the route. An error has a status from `400` to `599` and the body of point 39. The bank uses no other status: no other `2xx` and no `3xx`.
34. `200` means that the bank did all of what the route is for, and that the body is its whole answer. The bank never returns `200` with part of an answer, with a fault inside the body, or to hide that it could not answer.
35. An answer about business is a result, also when the answer is no. A rejected payment instruction is a `200` with the rejection and its reason (ADR 0005 point 45). An empty page is a result, and it means only what ADR 0005 point 33 says.
36. An error carries nothing of a result: no entry, no cursor, no balance, no payment id. A client that gets an error keeps what it held. That is what "the cursor does not move" means.
37. An error does not say that nothing happened. The bank may have recorded an instruction before the fault (ADR 0005 point 43). The client learns the outcome by sending the same request again, which leads to the one answer (point 28).
38. Whatever is neither a result nor an error is a **failure**, and a client treats it as it treats an error: no response, a time-out, a status other than `200` with no error body (from a proxy, for example), or a `200` whose body is not what the description gives. The client stores nothing and comes again.

### The shape of an error

39. The body of an error is a problem details object (RFC 9457) with these members:

    | Member | Holds |
    |---|---|
    | `status` | The HTTP status of the response, as a number. |
    | `kind` | The error kind (point 43): a fixed word. |
    | `title` | A short text for the kind. |
    | `detail` | A text about this one case. It may be absent. |
    | `traceId` | The id under which the bank's telemetry has the request, for a person to quote. |

    A spec may add a member by a contract change: the list of the fields that were wrong in a request, for example.
40. A client decides by the status and the kind, and by nothing else. The texts are in English and are for a person. They may change without a new version. The problem details member `type` does not tell kinds apart, and a client ignores it.
41. An error never contains a credential; anything about another corporate customer, or about an account that the credential may not use; the name of a backend; or the bank's internals, such as a stack trace or a piece of SQL.

### Error kinds

42. **The status says whether to send again.** With `4xx`, the same request gets the same error until something else changes: the request, the credential, or what a person has done. With `5xx`, the same request may succeed later. The bank never uses a `4xx` for a condition that passes by itself, and never a `5xx` for one that does not. A client that meets a kind it does not know goes by this.
43. The error kinds:

    | Kind | Status | When | The same request, sent again |
    |---|---|---|---|
    | `invalidRequest` | `400` | The request is not one that the description allows: JSON that cannot be read, a field that is missing or unknown, a value outside its form. This includes an amount that ADR 0004 point 16 refuses. | Gets the same error. Nothing was recorded (ADR 0005 point 43). |
    | `unknownCursor` | `400` | The cursor is unknown (ADR 0005 point 40). | Gets the same error. A person must act. |
    | `unauthenticated` | `401` | There is no credential, or the bank does not accept it. | Gets the same error until the credential is put right. |
    | `unknownAccount` | `404` | The account does not exist, or it is not one that the credential may use (point 65). | Gets the same error. A person must act. |
    | `unknownRoute` | `404` or `405` | The path or the method is not in the contract. This includes a major version that is not served. | Gets the same error. |
    | `instructionIdReused` | `409` | The corporate customer has already used the instruction id with other content (ADR 0005 point 46). | Gets the same error. The first instruction is untouched. |
    | `internalError` | `500` | A fault in the bank. | May succeed later. |
    | `feedStopped` | `503` | The request starts at the serving limit of a stopped feed (ADR 0005 point 34). Only this account is affected. | Succeeds once the feed starts again. |
    | `unavailable` | `503` | The bank cannot answer now: something it needs cannot be reached, or the business date is not taking business (ADR 0003 point 33). | May succeed later. |

    Where HTTP has a more exact `4xx` status for a request that breaks HTTP's own rules, such as a media type that the route does not take, CH1 may use it with the kind `invalidRequest`.
44. The error kind is an open enumeration (point 59). A spec that needs a new kind adds it by a contract change, with a status that keeps point 42. A limit on how often a client may call, if one is ever needed, is such a kind: it passes by itself, so its status is `503`, not `429`, and the response carries a `Retry-After` header. A case never moves from one kind or one status to another inside a major version (point 17).
45. The credential is checked before anything of the request is read: the account, the cursor, the body. A request with no good credential gets `unauthenticated` whatever else is wrong with it, and learns nothing more.

### Names

46. The name of a field is the glossary's term for it, in lowerCamelCase: `valueDate`, `endToEndId`, `returnOf`. An abbreviation is written as a word (`Id`). The same thing has the same name on every route.
47. Where ISO 20022 has the element, in the camt messages for statements and the pain messages for instructions, the field takes ISO's meaning unchanged. The description names the message and the element for each such field, so that the mapping to camt.053 (CH8) is already written down. The name is ISO's name in words, by way of the glossary. It is not the XML tag.
48. Where ISO 20022 has nothing, the field is the bank's own, and the description says so. A cursor, the statement balance as at a cursor, and return of are of this kind.
49. Where ISO 20022 has a code set and the field means exactly what that set means, the values are ISO's codes, unchanged. A return reason is the first case. CH1 and CH4 say which fields these are.

### Values

50. **An id that the bank issues** (an entry id, a payment id) is a string of 1 to 35 characters, each a letter `A` to `Z` or `a` to `z`, a digit, or a hyphen. The description gives it no other form: it is not described as a number or as a GUID. A client compares it exactly and as a whole (ADR 0005 point 7). 35 is the length that ISO 20022 gives its references, so the same id fits in a camt.053 document.
51. **An id that a client supplies** (an instruction id) has the same form: 1 to 35 of the same characters. Another value is refused with `invalidRequest`. It is never trimmed, and its case is never changed. `abc` and `ABC` are two ids. The bank gives it back exactly as it came (ADR 0005 point 8).
52. **A cursor** is a string of the characters that need no escaping in a URL: letters, digits, `-`, `.`, `_` and `~`. CH3 states its greatest length, which does not grow inside a major version. What is in it is the channel layer's business (ADR 0005 point 36).
53. **A date** is a string in the form `yyyy-MM-dd`. It is a business date as the backend recorded it, with no time of day and no time zone, and nothing converts it (ADR 0003 point 19). The description says so on every date field. The name of a date field ends in `Date`.
54. **An instant**, where the contract has one, is the system time in UTC, as a string in the form `yyyy-MM-ddTHH:mm:ssZ`: whole seconds, always with `Z`, never with an offset. The name of such a field ends in `DateTime`. An instant on the contract decides nothing (ADR 0003 point 4).
55. **An amount and its currency are one object** with two members, `amount` and `currency`, and it is the same object wherever money appears. `amount` is the string of ADR 0004 point 34, and `currency` is the currency's code. The schema has no amount without a currency. CH1 names the fields that hold the object.
56. The amount of a movement is greater than zero, and its direction is a field beside it (ADR 0004 point 7). A balance carries its own sign: a negative balance is written with a minus sign, and there is no field for its direction. Zero is never written with a sign.
57. A JSON number is used only for a count, and is always a whole number. An amount, an id and a date are never a number.
58. **Text** is kept as it was given. The bank does not trim it, change its case or normalise it, and it gives it back exactly. The description states a greatest length for every text field. A length is counted in Unicode code points, as JSON Schema counts `maxLength`, and the channel layer counts it the same way: a character outside the basic plane counts as one. A text in a request that is too long is refused. It is never cut.
59. **An enumeration** is a string, matched exactly. The bank's own values are words in lowerCamelCase (`accepted`). ISO's codes are written as ISO writes them (point 49). In a request, a value that the bank does not know is refused. For every enumeration in a response, the description says whether it is **closed** or **open**. A closed one gains a value only with a new major version. An open one may gain a value with a minor version, and the description says what a client does with a value it does not know.
60. A field that has no value is left out. The bank never writes `null`, and never an empty string in place of nothing. A `null` in a request is refused. For every field of a response, the description says whether it is always present.

### Authentication

61. Every route of the outward contract needs a credential. The contract has no route for everyone.
62. The description declares how a credential is presented once, for all routes. CH7 chooses the mechanism. Until then the description holds a stand-in that CH1 chooses, and the version stays below `1.0.0` (point 15).
63. The bank knows the corporate customer from the credential alone. No path, field or header names the corporate customer. A request names an account, and the credential decides whether it may be used.
64. A credential travels in a header or in the TLS handshake. It is never part of a URL or of a body. Outside a single machine, the contract is served over TLS only.
65. An account that the credential may not use gets exactly what an account that does not exist gets: `unknownAccount`. A client cannot learn from the bank which accounts exist.
66. Issuing, replacing and withdrawing a credential are not on the contract. They are the bank's own work (CH7). Replacing a credential changes nothing that a client holds: instruction ids belong to the corporate customer, not to the credential (ADR 0005 point 42).

### Checks and building

67. The contract tests are in `Contract.Tests` (ADR 0001 point 46). They are of three kinds.
    - Without a running bank: the description is valid OpenAPI; every contract example is valid under it; every route and every error kind has an example.
    - Against a running `bank-api`, over HTTP, for every backend: every response is valid under the description, and a field that the description does not have fails the test; a request that breaks a rule gets the error kind of point 43; every route under `/v<major>/` is in the description. For the Fineract adapter, `bank-api` runs against a stand-in for Fineract's API that answers with recorded responses in the wire shape Fineract documents, so no contract test needs a running Fineract. For the new core, `bank-api` runs with the new-core adapter. A case that depends on the backend's state, such as a backend that cannot be reached or a core that is closing its day, is set up through a test hook of each backend.
    - The behaviour that a consumer relies on, listed in ADR 0005 point 58.
68. The contract tests read and write JSON by the description, not through the wire types of `Channels`. If they shared those types, a field renamed by mistake would be renamed on both sides and the tests would still pass.
69. A contract change is made in this order: the description, its examples, the version and the changelog, with the spec (point 14); then the contract tests, which fail; then the handler.
70. CH1 builds the frame: the description with what every route shares (the error, the amount, how a credential is presented), the examples of the error kinds, the version header, and `Contract.Tests`. Each later CH item adds its routes by a contract change of its own.

## Consequences

What this gives:

- One file says what the bank offers. A consumer's author reads it, copies the examples, and notes one version.
- A client can tell a result from everything else by one rule: status `200` and a body that fits. Nothing that is not a result can pass for an empty page.
- A client that knows no error kind at all still does the right thing by the status: `4xx` needs a change, `5xx` needs time.
- Any request can be sent again without harm, so a client needs no special case for a lost answer.
- The contract can grow for years inside one major version. Routes, fields, open values and error kinds are added, and a connected client does not notice.
- A consumer keeps its place across a major version: its cursor, its entry ids and its idempotency records are still good.
- Nothing on the wire shows the backend, so a cutover is not a contract change.
- The questions that ADR 0003, ADR 0004 and ADR 0005 left open are answered in one place, and every later spec writes its fields the same way.
- The mapping from each field to ISO 20022 is in the description before the camt.053 document is built.

What it costs:

- The contract is written twice by hand: once as the description and once as the wire types in `Channels`. Only the contract tests keep them in step.
- The description is ahead of the code while an item is being built. A reader has to look in `docs/contracts/README.md` for the version that has landed.
- A strict bank refuses a request that a lenient one would have taken. A client with one extra field gets `invalidRequest`.
- A breaking change is dear. A second major version means two sets of handlers and two sets of contract tests against every backend, until the old one is removed. And nothing forces a consumer to move.
- The first consumer's adapter has more to translate than against its simulator: an amount that is an object with a string, ids of at most 35 characters, error kinds. These are differences of wire shape. No behaviour that [../consumers/mywealth.md](../consumers/mywealth.md) lists is changed.
- Two error kinds share `400`, two share `404` and two share `503`. A client that goes by the status alone cannot tell an unknown account from a wrong base URL.
- No `2xx` other than `200` and no `null` are narrower than what HTTP and JSON allow. Generic tooling may have to be told.

What is left open or is weaker than it looks:

- The description cannot say everything. That a page's balance is the one before it plus the entries between is prose and a contract test, not a schema. A consumer's author who reads only the schemas misses it.
- The rules of point 23 bind a client that the bank cannot test. A consumer that fails on an unknown field breaks on a minor version, and the bank learns of it from the consumer. The reference consumer proposed in [../roadmaps/README.md](../roadmaps/README.md), section 7, could follow the rules to the letter. It is still undecided.
- Whether a change is breaking is judged by a person who reads points 16 and 17. Suggestion: CH1 adds a check that compares the description with the one of the last landed version and fails on a removed field or a narrowed request. Not decided.
- Before `1.0.0` nothing protects a client. That is safe only while no real consumer is connected, and it rests on the user declaring `1.0.0` in time.
- What is said here about outside standards is from memory and not from their texts: that OpenAPI 3.1 takes its schemas from JSON Schema, that RFC 9457 allows members of one's own and an absent `type`, and that ISO 20022 limits its references to 35 characters. CH1 checks each, and this ADR is amended where one is wrong.
- No .NET tool has been chosen to check a response against an OpenAPI 3.1 description. CH1 chooses one. If none is good enough, CH1 proposes another way to keep point 67, and this ADR is amended.
- ISO 20022's own names and code sets are not in this repository and cannot be linked from it. The description quotes the name of each element it uses. CH1 takes them from the message definitions.
- Which characters a text may hold is for CH1. A name with a macron must pass.
- How an account is named in a path or a body is for CH1. A New Zealand account number is written with hyphens and may one day be another market's.
- Point 42 holds for what the bank writes. A proxy in front of the bank may answer with a status of its own choice. Point 38 covers a response with no error body. CO1 keeps a proxy from writing one that looks like the bank's.
- Whether a page carries the system time of the feed's last check that agreed (ADR 0005, Consequences) is still for CH3. If it does, it is an instant in the form of point 54.
- The end-of-day statement as camt.053 (CH8) is an XML document. The values of points 50 to 60 do not apply inside it. Its route, its errors and its credential are those of this ADR.
- Two major versions served at once must both read the same channel store (point 20). A new major version that needs the store to hold other facts is more than a contract change.

## Alternatives considered

- **ISO 20022 XML messages as the API**: camt.053 to read and pain.001 to pay. The messages are a standard as they are. An end-of-day statement gives neither the entries after a cursor nor the balance as at a cursor, and no customer-to-bank message returns an inward payment. Ruled out before this ADR. camt.053 is offered beside the feed (CH8).
- **An existing open banking standard taken whole**, such as the account information and payment initiation APIs that banks publish for third parties. Its shapes are known to many clients. Such a standard is built around a customer's consent to a third party, and has no feed by cursor with a balance. From memory. An open banking API is a later candidate ([../overview.md](../overview.md), section 7). Rejected.
- **ISO 20022's XML tags as JSON names** (`CdtDbtInd`, `BookgDt`). Nearest to the messages. Hard to read, and half of the contract's fields have no tag at all. Rejected in favour of the glossary's terms.
- **The description generated from the code.** One source, and they cannot disagree. The contract would then follow the code, and a renamed property would change the contract with no one deciding it. Rejected: the contract comes first.
- **Server code generated from the description.** No wire types to write by hand. It adds a generator to the build, and its output decides how `Channels` is written. Rejected for now: the contract is small, and the contract tests do the same work.
- **The description split into many files, with the examples inside it.** Smaller files. A consumer could not take one file, and could not copy an example without tooling. Rejected.
- **A copy of every version kept in the tree.** Any version can be read without git. The folder would then say many things that are no longer true. Rejected: git keeps them.
- **The version in a header or a media type.** Paths stay clean. A path shows in every log and every configuration what a client was built for, and a request with no version cannot happen. Rejected.
- **A version by date, chosen by each client.** A client pins the day it was built, and the bank keeps every earlier behaviour. That is a great deal of machinery for one consumer. Rejected.
- **No version: never break.** Nothing to manage. One wrong decision would then stay for ever, and the contract is being designed for the first time. Rejected.
- **Two numbers and no patch.** Simpler. A consumer that notes a version could not tell a corrected example from a new field. Rejected.
- **A fixed period after which an old major version is removed.** Usual for a public API with many clients. This bank knows each of its consumers by name. Rejected.
- **A lenient bank that ignores unknown fields in a request.** The usual advice, and kinder to a client. See point 24: an ignored field in a payment instruction is an instruction carried out otherwise than it was meant. Rejected.
- **An error shape of the bank's own.** Complete freedom. Problem details is a standard, has a media type that marks an error before the body is read, and is what an HTTP framework writes by itself. Rejected.
- **The error kind as the `type` URI of problem details.** That is the standard's own place for it. A URI needs a name that the bank owns, and the bank's base URL is configuration that differs from one machine to the next. Rejected in favour of a member of its own.
- **An error inside a `200`**, as a status field in the body. A client reads one shape. A client that forgets the field reads an error as a result, which is the silence that looks like calm. Rejected.
- **A rejection as a `4xx`.** It looks like a refusal. A rejection is the bank's recorded answer and uses up the instruction id. An error is no answer. One status class for both would make a client guess which it holds. Rejected.
- **An empty result as `204` or `404`.** No body to build. An empty page still carries a cursor and a balance. Rejected.
- **One status for every error, with the kind in the body.** One rule. A client that reads no body, or gets none, would know nothing. Rejected.
- **Ids described as GUIDs.** A client can validate them. The bank could then never change how it makes an id. Rejected.
- **Ids of up to 100 characters**, which is what the first consumer takes. More room. An id of more than 35 characters does not fit an ISO 20022 reference. Rejected.
- **A date with a time or an offset.** It is what many JSON libraries write by themselves. A business date has no time zone, and a reader would convert it and be a day out for half of every day. Rejected.
- **The amount and its currency as two fields side by side.** Flatter, and what the first consumer's simulator has. A field could then be added without its currency, and a page's balance would take its currency from somewhere else. Rejected.
- **A balance with a credit or debit indicator and no sign**, as ISO 20022 writes it. The same as camt.053. A reader that forgets the indicator turns an overdrawn account into a balance in credit. A movement always has a direction, and a balance is one figure. Rejected. CH8 turns the sign into the indicator.
- **`null` for a field with no value.** Every field is always present. A client then has two ways to meet "nothing", and a reader that tells them apart differs from one that does not. Rejected.
- **Every enumeration open.** Nothing ever breaks on a new value. A client would need a rule for every unknown value, also where none makes sense, such as a third direction of a movement. Rejected.

## Amendments

### 2026-12-21: what CH1 decided and checked

The [CH1 spec](../features/ch1-the-frame-of-the-outward-contract.md) was accepted. It decides what this ADR left to it, and it checked what this ADR said from memory.

- **Point 12.** The header that carries the full version is `MyBank-Contract-Version`. It is on every response to a path under `/v<major>/`, errors included, `unauthenticated` among them, and a request to a major version that is not served (CH1 R17).
- **Point 39.** The member `type` is absent, so RFC 9457 reads it as `about:blank`, and for that the RFC says that `title` "SHOULD be the same as the recommended HTTP status phrase". The bank's `title` is a fixed text for the kind instead, since two kinds can share a status. That "should" is not followed, for that reason.
- **Point 43.** Two more exact statuses are used with the kind `invalidRequest`: `413` for a body that is too large, and `415` for a body that is not JSON. They are in the description from `0.1.0` and are first served by CH4. A response with the status `401` carries a `WWW-Authenticate` header, and one with `405` an `Allow` header, as HTTP asks (RFC 9110).
- **Point 57.** A JSON number is also used for the `status` of an error, as RFC 9457 has it and as point 39 says. It is always whole.
- **Point 62.** The stand-in is a secret in the header `Authorization`, with the scheme `Bearer`. The secrets are configuration of `bank-api`, under `Channels:StandInCredentials`, one for each name (CH1 R19, R20).
- **Point 67.** The contract tests read the description with `Microsoft.OpenApi.YamlReader`, which says whether it is valid OpenAPI, and check a JSON value against a schema with `LateApexEarlySpeed.Json.Schema`, under JSON Schema 2020-12. A test reads what the bank writes in the closed reading: every object that has `properties` allows no other property, and every open enumeration allows only the values it lists (CH1 R26, R27).
- **"What is left open": what was said from memory.** CH1 checked the three things against their texts, and each holds. OpenAPI 3.1.1 takes its schema object as a superset of JSON Schema Draft 2020-12, and a `$ref` may stand beside other keywords; the description is written as `3.1.1`. RFC 9457 allows members of one's own and an absent `type` (sections 3.1, 3.2 and 4.2.1). ISO 20022 gives its references the type `Max35Text` (`EndToEndId`, `NtryRef`, `AcctSvcrRef`, `InstrId`, `MsgId` in `camt.053.001.08` and `pain.001.001.09`), and its amount, `ActiveOrHistoricCurrencyAndAmount`, is not below zero, so the sign of a balance is the bank's own (point 56).
- **"What is left open": the tool.** Chosen, as point 67 now says.
- **"What is left open": the characters of a text.** A text holds any character of any script but a control character, a line or paragraph separator, U+FFFE and U+FFFF, and is at least one character long (the schema `Text` of the description).
- **"What is left open": how an account is named.** By its account number, in the one spelling `BB-bbbb-AAAAAAA-SSS`. In a path it is a segment, and in a body the field is `accountNumber` (the schema `AccountNumber`).
- **"What is left open": a check for breaking changes.** Not built by CH1: below `1.0.0` a breaking change is allowed, and there is no landed version to compare with before CH3. The item that takes the contract to `1.0.0` builds it, or says why not.

### 2026-12-22: operator routes

[ADR 0007](0007-operator-routes.md) was accepted.

- **Point 3.** The path of every operator route begins with `/operator/`, and an operator route is served at the operator listener, which is another address than the one that serves the outward contract. A contract path gets `404` with no body there, and an operator path gets the same at the contract's address (ADR 0007 points 7 and 11). An operator route is written by the conventions of this ADR that ADR 0007 point 22 names, and is bound by none of its promises to a client (ADR 0007 point 27).

### 2026-12-22: the stand-in for Fineract

The [CH9 spec](../features/ch9-the-fineract-adapter-reading.md) was accepted.

- **Point 67.** The stand-in for Fineract's API does not only play recorded responses back. It holds accounts, transactions and a journal, and answers from them, so that a test can follow a second run of intake, and later a payment to its entry. It is the library `FineractStandIn`, and its own tests hold it to canned responses of Fineract 1.16.1: for each, the stand-in in the same state gives every member the adapter reads, with the same value (CH9 R31 to R34). No contract test runs against a real Fineract (CH9 R39).

### 2026-12-22: the statement feed

The [CH3 spec](../features/ch3-the-statement-feed.md) was accepted.

- **Point 49.** The direction of an entry is the second field that holds ISO's codes: `CRDT` and `DBIT`, the credit and debit indicator (CH3 R5).
- **Point 52.** The greatest length of a cursor is 200 characters (CH3 R2).
- **Point 67.** The contract tests start both hosts, on a database of their own, and set the bank up through operator routes. They reach a backend's state through the test backend: what a test asks of a backend, in the bank's words, with one implementation for each backend that exists (CH3 R29 to R31).
- **"What is left open": the time of the last check that agreed.** A page carries it, as `checkedDateTime`, in the form of point 54. It is of the feed at the time of the answer, and is absent until the first check that agreed (CH3 R26).
- **"What is left open": the reference consumer.** Built by CH3, as code of `Contract.Tests`. It keeps point 23 to the letter, and every contract test that pulls a feed pulls through it (CH3 R34).

### 2026-12-22: payment instructions

The [CH4 spec](../features/ch4-payment-instructions.md) was accepted.

- **Point 43.** The kinds `instructionIdReused` and `unavailable`, and the statuses `413` and `415` of `invalidRequest`, are first served by the route that takes a payment instruction (CH4 R9 and R13). An amount in another currency than the account's is `invalidRequest`, and leaves no record (CH4 R12).
- **Point 49.** The reason of a rejection is the third field that holds ISO's codes: a code of the external code set for status reasons, as an open set. CH4 gives `AM04` (CH4 R5). The answer itself, `accepted` or `rejected`, holds the bank's own words, as point 59 writes them: no code of ISO's transaction status means that the account has been debited (CH4 R4).
- **Point 50.** A payment id takes its meaning from ISO's account servicer reference, in `pain.002.001.10` (CH4 R4).

### 2026-12-23: simulated clearing

The [CH5 spec](../features/ch5-simulated-clearing.md) was accepted.

- **Point 16.** Version `0.4.0` adds no route and no field. It says what a client may rely on of two sorts of entry, an inward payment and a payment that came back, and so makes promises about a response stronger. That is a compatible change, and the version is a minor one (CH5 R2).
- **Point 49.** The return reason is served, from version `0.4.0`: a code of the external code set for return reasons, as an open set. The bank gives six: `AC01`, `AC04`, `AC06`, `AG01`, `MD07` and `MS03` (CH5 R5). It is always there on the entry by which a payment came back, and never on an entry made from an undoing (CH5 R4).

### 2026-12-23: the return of an inward payment

The [CH6 spec](../features/ch6-return-of-an-inward-payment-and-recalls.md) was accepted.

- **Point 48.** A return instruction has two fields, `instructionId` and `returnOf`, and both are the bank's own: ISO 20022 has no message by which a customer returns a payment. Its answer keeps the elements of `pain.002` that the answer to a payment instruction has (CH6 R3 and R4).
- **Point 49.** From version `0.5.0` a rejection has two more codes of the external code set for status reasons: `AG09`, no inward payment of the account is named, and `FF12`, the inward payment has gone back already (CH6 R4). And there are two more return reasons, on the debit entry of an inward payment that went back: `MS02` when the client sent it back, and `FOCR` when it was recalled. The bank gives these two itself, and takes neither from an operator (CH6 R6).

### 2026-12-23: credentials

The [CH7 spec](../features/ch7-credentials-and-what-the-bank-reports.md) was accepted.

- **Points 15 and 17.** How a credential is presented is fixed, from version `0.6.0`. So the user may declare `1.0.0`, and has not yet. From `1.0.0` on, a change in how a credential is presented that a client has to act on is a breaking change (CH7 R1).
- **Point 43.** A request whose credential the bank could not check, because its store did not answer, gets `500` with the kind `internalError`, and never `unauthenticated`: the bank does not call a credential bad that it could not check (CH7 R13).
- **Point 62.** The mechanism is a secret that the client presents with each request, in the header `Authorization` with the scheme `Bearer`. A secret is an opaque string of at most 200 characters. The stand-in and its configuration go (CH7 R2, R3 and R21).
- **Point 66.** An operator issues a credential, through an operator route, and is given its secret once. A corporate customer may have a second credential while the first is being replaced, and both are good until an operator withdraws the first. A credential does not expire. A withdrawal holds from the next request, since the bank reads its store for every request (CH7 R9, R12 and R15 to R18).
- **"Alternatives considered": OAuth2 client credentials.** Widely known, and a token that is read on its way is soon worthless. It puts a token route on the contract whose request is a form, and whose result and error have other shapes and names than points 26, 39 and 46 allow. A token that ends by itself makes a request that was good a minute ago a `4xx`, against point 42. And the bank would be an issuer of tokens for one consumer. Rejected.
- **"Alternatives considered": mutual TLS.** No secret travels. It would decide where TLS ends, which is CO1's, and would end the plain local run, which needs no trusted certificate (SK3 R19). Rejected. A second mechanism beside the first would be a compatible change.

### 2026-12-23: the end-of-day statement

The [CH8 spec](../features/ch8-the-end-of-day-statement-as-camt-053.md) was accepted.

- **Points 26 and 33.** One result of the contract is not JSON. The end-of-day statement is an XML document, a `camt.053.001.08` message of ISO 20022, with the media type `application/xml` and the status `200`. The description names the message and lists the elements that the bank writes, and gives no schema of its own: ISO's schema is the schema. Every error is JSON, those of the statement's route among them, and so is the body of every request (CH8 R3 and R22).
- **Points 43 and 44.** Two more kinds, from version `0.7.0`. `unknownStatement`, with the status `404`: the account has no statement of the date and will have none. `statementNotReady`, with the status `503`: the bank has not made the statement of the date yet, which passes by itself. `feedStopped` is also what a request gets for a statement that is not made, while the account's feed is stopped (CH8 R7 and R25).
- **Point 47.** The mapping to camt.053 was used for the first time, and no field was found wrong. A kind is written as a bank transaction code of the bank's own, in the feed's words. A return of is a reference of the bank's own, beside the end-to-end id. An entry made from an undoing has ISO's reversal indicator, and an entry by which a payment came back or went back has not: it is a new movement of money, with a return reason (CH8 R4 and R6).
- **Point 56.** Inside the document a balance has no sign. ISO's credit or debit indicator stands beside it: `CRDT` for zero or more, and `DBIT` below zero (CH8 R5).
- **Point 67.** The contract tests hold every document to ISO's schema of its message, which `Testing` keeps as a file, and to the list of elements in the description: an element that holds a value and is not in the list fails the test (CH8 R29 to R31).
- **"What is left open": the end-of-day statement.** `GET /v1/accounts/{accountNumber}/statements/{statementDate}`. A statement is made once the backend has ended its date and a backend balance check has agreed after that, and it never changes (CH8 R2, R14 and R28).

### 2026-12-23: what a backend refuses

The [CH10 spec](../features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) was accepted.

- **Point 10.** The folder of a major version keeps one copy of an earlier description: the landed description, `openapi.landed.yaml`, which is the description of the version that the bank serves. It is the same as `openapi.yaml` but for the time in which an item with a contract change is being built. The commit that moves the landed version copies the one over the other (CH10 R35).
- **Point 49.** Four more codes of a rejection, from version `0.8.0`, from ISO 20022's external code set for status reasons: `AC04`, the account is closed; `AC06`, the account is blocked; `AC01`, the backend has no account with this number; and `AM03`, the backend keeps the account in another currency. Each is about the account in the path, for a payment instruction and for a return instruction alike (CH10 R3).
- **"What is left open": a check for breaking changes.** Built by CH10, as a check of `Contract.Tests` that needs no bank. It compares the description with the landed description, and gives a finding, with its place, for each difference that point 17 calls breaking and that a shape can show. Below `1.0.0` it reports. From a landed version of `1.0.0` on it fails. It also fails, at every version, when a description has changed and its version has not, or when the described version is below the landed one. A change of meaning is still for a person to judge (CH10 R35 to R38).
- **2026-12-24, points 19 and 30** ([CH11](../features/ch11-work-that-holds-up-other-work-and-small-corrections.md) R11 to R14 and R17). Point 19 is used for the first time for what the bank served and the description never had: an amount of more than 21 characters, a path parameter that is encoded twice, a path with an empty segment, and a method in another letter case. The code comes to the description, each of the four is refused, and there is no new version. Point 30: a path is matched whole, an empty segment counted as one, and the value of a path parameter is decoded once. The methods of a route are `GET` and `POST`, in those letters.
- **2026-12-30, point 67, the hooks of a test backend** ([MG1](../features/mg1-the-new-core-as-the-second-backend.md) R30 to R32). Each backend has the hooks of the states that it can be in, and not of every state that a backend can be in. A backend in another process can be out of reach, and can lose an answer. The new core is in the process of the hosts and can do neither, and a date of it can stay closing. A contract test that needs a state runs against the backends that have it. The two hooks of the new core reach the database of the bank under test, because no route can make either state. A contract test itself still reaches it by nothing but HTTP.
