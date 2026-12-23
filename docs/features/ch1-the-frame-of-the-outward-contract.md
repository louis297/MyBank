---
title: "CH1: The frame of the outward contract"
status: accepted
language: en
created: 2026-12-21
updated: 2026-12-24
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/ch-channel-layer.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/contracts/README.md
  - docs/features/sk1-solution-and-reference-checks.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/ch11-work-that-holds-up-other-work-and-small-corrections.md
---

# CH1: The frame of the outward contract

The first item of the [CH roadmap](../roadmaps/ch-channel-layer.md). It relies on [ADR 0006](../adr/0006-form-of-the-outward-contract.md) for the form of the contract, and on [ADR 0001](../adr/0001-modules-and-hosts.md) for where its code lives. It names [ADR 0004](../adr/0004-money-currency-and-rounding.md) and [ADR 0005](../adr/0005-the-channel-layer-owns-its-store.md) for the values that the contract writes.

## Summary

CH1 gives the outward contract its frame: everything that every route will share, before there is a route.

It adds:

- `docs/contracts/`, with the contract description at version `0.1.0`, its changelog and the examples of the error kinds. They are written with this spec and are accepted with it (ADR 0006 point 14);
- the rules by which the description is written, so that every later item writes its routes the same way, and the checks that keep them;
- the frame in `Channels`: what a request under `/v1/` gets before, around and after a route. It checks the credential, answers a path that is no route, turns a fault into an error, and writes the two headers that every response carries;
- a stand-in for a credential: a secret in the `Authorization` header;
- `bank-api` composing its first module;
- two test projects, `Contract.Tests` and `Channels.Tests`.

When CH1 has landed, the repository has these new files and projects:

```
docs/contracts/
  README.md
  v1/openapi.yaml
  v1/CHANGELOG.md
  v1/examples/errors/*.json
tests/
  Contract.Tests/MyBank.Contract.Tests.csproj
  Channels.Tests/MyBank.Channels.Tests.csproj
```

CH1 adds no route, no table and no domain type. `bank-api` then answers every request under `/v1/` with an error: `unauthenticated` without a good credential, and `unknownRoute` with one. The first result is CH3's.

It leaves these to later items:

- reading a request: its query parameters and its body, and with them `invalidRequest`. CH3 built the reading of the query ([CH3](ch3-the-statement-feed.md) R14). CH4 built the reading of a body ([CH4](ch4-payment-instructions.md) R9);
- the corporate customer behind a credential, and the accounts it may use: CH3 (CH roadmap, section 7, row 4);
- the mechanism of a credential: CH7;
- a backend. With CH1 alone the contract tests ran against a `bank-api` that had none. Since CH3 they run once for each backend, against the bank under test ([CH3](ch3-the-statement-feed.md) R29 and R36);
- a check that finds a breaking change. [CH10](../roadmaps/ch-channel-layer.md) builds it (see "The choices the roadmap left").

### The choices the roadmap left

The CH roadmap left these choices to this spec (section 7, rows 7 to 10).

| Choice | Decided | Rule |
|---|---|---|
| The header that carries the version | `MyBank-Contract-Version`. | R17 |
| The stand-in for a credential | A secret in the header `Authorization`, with the scheme `Bearer`. The secrets were configuration of `bank-api` until [CH7](ch7-credentials-and-what-the-bank-reports.md), whose credentials are presented in the same way. | R19, R20 |
| How an example file is named | By the route's `operationId` and a case, or by the error kind. | R10 |
| The tool that checks a response | `Microsoft.OpenApi.YamlReader` reads the description and says whether it is valid OpenAPI. `LateApexEarlySpeed.Json.Schema` checks a JSON value against a schema. | R26 |
| A check for breaking changes | Not in CH1. Below `1.0.0` a breaking change is allowed, and there is no landed version to compare with before CH3. It was left to the item that takes the contract to `1.0.0`, and is CH10's since 2026-12-23 (CH roadmap, section 7, row 8). | |
| How an account is named | By its account number, in the one spelling `BB-bbbb-AAAAAAA-SSS`. In a path it is a segment, and in a body the field is `accountNumber`. | R8; the schema `AccountNumber` |
| Which characters a text may hold | Any, of any script, but a control character, a line or paragraph separator, U+FFFE and U+FFFF. A text is at least one character long. | R8; the schema `Text` |
| Whether the frame has a route | No. The contract tests of CH1 see errors only. | R27 |

### What was checked against the texts

ADR 0006 says three things from memory and asks CH1 to check them.

| ADR 0006 says | Checked against | Found |
|---|---|---|
| OpenAPI 3.1 takes its schemas from JSON Schema. | The OpenAPI Specification, version 3.1.1 | So it is: a schema object is "a superset of the JSON Schema Specification Draft 2020-12". A `$ref` may stand beside other keywords. The description is written as `3.1.1`. |
| RFC 9457 allows members of one's own, and an absent `type`. | RFC 9457, sections 3.1, 3.2 and 4.2.1 | So it is. An absent `type` means `about:blank`, and for that the RFC says that the title "SHOULD be the same as the recommended HTTP status phrase". The bank's title is a text for the kind (ADR 0006 point 39), since two kinds can share a status. That is a "should" not followed, for that reason. |
| ISO 20022 limits its references to 35 characters. | The schemas of `camt.053.001.08` and `pain.001.001.09`, as ISO publishes them | So it is: `EndToEndId`, `NtryRef`, `AcctSvcrRef`, `InstrId` and `MsgId` are of the type `Max35Text`. An amount is of the type `ActiveOrHistoricCurrencyAndAmount`: not below zero, with its currency as an attribute. So the sign of a balance is the bank's own (ADR 0006 point 56), as the ADR already says. |

Three more things were found while this spec was written, and ADR 0006 is amended for each when this spec is accepted:

- ADR 0006 point 57 says that a JSON number is used only for a count. The `status` of an error is a JSON number too, as RFC 9457 has it and as point 39 says.
- ADR 0006 point 43 lets CH1 use a more exact `4xx` status with the kind `invalidRequest`. Two are used: `413` for a body that is too large, and `415` for a body that is not JSON. The description has them from `0.1.0`. The first route with a body serves them (CH4).
- A response with the status `401` carries a `WWW-Authenticate` header, and one with `405` an `Allow` header: HTTP asks for both (RFC 9110).

## Rules

Words used below.

- A **contract path** is a path whose first segment is the letter `v` followed by one or more digits: `/v1`, `/v1/anything`, `/v2/anything`. Segments are compared as ASP.NET Core compares them, without regard to letter case.
- The **frame** is the code in `Channels` that every request to a contract path passes through.
- The **described version** is the `info.version` of the contract description. The **landed version** is the one the bank serves (glossary, "Contract version").
- The **closed reading** of a schema takes every object that has `properties` as allowing no other property, and every open enumeration as allowing only the values it lists. The description leaves a response open, so that a client's own check does not fail on a field it does not know. The contract tests read what the bank writes in the closed reading, so that the bank writes nothing the description does not have (ADR 0006 point 25).
- A **field** is a property of an object schema.
- The **route table** is the list of the routes of the outward contract that `Channels` maps: for each, its method and its path.
- A **problem** is one line of text that says one thing that is wrong, as in SK3.

### The contract's files

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **Layout.** `docs/contracts/` holds `README.md` and one folder for each major version that is served. There is one, `v1/`, with `openapi.yaml`, `openapi.landed.yaml`, `CHANGELOG.md` and `examples/`. The second is the contract description of the version that has landed, and is there when one has ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R35). Nothing else is in `docs/contracts/` or in `v1/`. The two Markdown files carry the front matter of [../README.md](../README.md), with the status `note`. | ADR 0006 points 8 to 10 | Contract tests |
| R2 | **The table of versions.** `docs/contracts/README.md` has one table whose columns are "Major version", "Folder", "Described" and "Landed", with one row for each folder of R1. "Described" holds a version. "Landed" holds a version, or the word `none` while the bank does not serve that major version. | ADR 0006 point 9 | Contract tests |
| R3 | **The changelog.** `CHANGELOG.md` has one heading of the second level for each version, which is the version and nothing else (`## 0.1.0`), newest first. The text under it names the item that brought the version. | ADR 0006 point 12 | Contract tests for the headings; review for the text |
| R4 | **The versions agree.** A version is three whole numbers with points between them, with no leading zero. The described version of R2 is the `info.version` of the description, and is the first heading of the changelog. The headings of the changelog fall from each to the next. The landed version, when there is one, is a heading of the changelog and is not above the described version. The major number of every version in `v1/` is `0` or `1`. | ADR 0006 points 11 to 15 | Contract tests |
| R5 | **The description is one valid OpenAPI document.** Its `openapi` is `3.1.1`. The reader of R26 reports no error and no warning for it. It is one file: every `$ref` in it begins with `#/`. It names no host: it has no `servers`. It promises no call to a client: it has no `webhooks` and no `callbacks`. Every key of `paths` begins with `/v1/`. | ADR 0006 points 1, 3, 5 and 29 | Contract tests |
| R6 | **How a route is written.** A path has only the methods `get` and `post`. Each operation has an `operationId`, which is a word in lowerCamelCase and is the id of no other operation, and a `description`. Its `responses` are `200` and `default`, and no other. `default` is a `$ref` to `#/components/responses/Error`. `200` has the two headers of R17 and one media type. That is `application/json`, whose schema is a `$ref` to an object schema; or it is `application/xml`, for a result that is a document of ISO 20022, with no schema, with `x-iso20022-message`, which names the message, and with `x-iso20022-elements`, the paths of the elements that the bank writes ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R29). A request body, where there is one, is required and has the one media type `application/json`, whose schema is a `$ref` to an object schema. A literal segment of a path is in lower case, with hyphens between words. A parameter is in the path or in the query, has a `description`, and its name is a word in lowerCamelCase. `security` is declared once, at the top, and no operation has one of its own. | ADR 0006 points 26, 27, 30, 33 and 61 | Contract tests |
| R7 | **How a schema is written.** A schema uses only these keywords: `type`, `properties`, `required`, `additionalProperties`, `items`, `minItems`, `maxItems`, `enum`, `const`, `pattern`, `minLength`, `maxLength`, `minimum`, `maximum`, `$ref`, `description`, and the extensions `x-extensible-enum`, `x-origin` and `x-iso20022`. `type` is one of `object`, `array`, `string`, `integer` and `boolean`: there is no `null` and no `number`. An object lists its fields in its own `properties`, and `required` names the fields that are always present. A string that a field holds has a `maxLength`, an `enum` or a `const`, of its own or through its `$ref`. The schema `Text` has none, so a field that refers to it gives one. An enumeration in a response is closed, written with `enum`, or open, written with `x-extensible-enum`, and never both. An object that a request body reaches, directly or through a `$ref`, has `additionalProperties: false`. The schema of a `200` body, and the schema `Error`, have no `additionalProperties`. | ADR 0006 points 4, 24, 57, 59 and 60 | Contract tests |
| R8 | **A field.** Its name is a word in lowerCamelCase. It has a `description`. It has an `x-origin`: `iso20022`, `rfc9457` or `bank`. With `iso20022` it has an `x-iso20022`: a list of at least one entry, each with an `element`, which is ISO's name for the element in words, and, unless the element is a data type that every message has, a `message`. Otherwise it has no `x-iso20022`. A field that refers to the schema `BusinessDate` has a name that ends in `Date` and not in `DateTime`, and no other field has. A field that refers to `Instant` has a name that ends in `DateTime`, and no other field has. A field that refers to `AccountNumber` is named `accountNumber`. | ADR 0006 points 46 to 48, 53 and 54 | Contract tests; review for whether the origin and the element are the right ones |
| R9 | **The error kinds.** The description has, at its top, `x-error-kinds`: for each error kind, the list of the statuses it can have, the usual one first. Every status is from `400` to `599`. The kinds are the values of the `x-extensible-enum` of the field `kind` of the schema `Error`, in the same order. At `0.1.0` they are the nine of the table under "Routes and wire shapes". | ADR 0006 points 43 and 44 | Contract tests |
| R10 | **The examples.** Every file under `examples/` is a JSON object in UTF-8, or, for a result that is a document, an XML document in UTF-8. It is in one of two places. `examples/errors/<kind>.json` is an error of that kind with the kind's first status, and `examples/errors/<kind>.<status>.json` one with another of its statuses. There is exactly one file for each kind and status of R9. Its `kind` and its `status` are the ones its name gives. `examples/<operationId>/<case>.request.json` is a request body of that operation, and `<case>.response.json` the body of its result, or `<case>.response.xml` when its result is a document; `<case>` is a word in lowerCamelCase. Every operation has at least one response example, and at least one request example when it has a body. No folder is named for an operation that the description does not have. Each example is valid under its schema in the closed reading. A document is held to ISO's schema of its message and to the paths that the description lists, and every path is in at least one example ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R29). | ADR 0006 points 6, 8 and 67 | Contract tests |
| R11 | **No backend and no consumer.** Nothing under `docs/contracts/` names a backend or a consumer: the words `Fineract` and `MyWealth` do not occur there, in any letter case. | ADR 0006 point 32; [../README.md](../README.md), "Working with outside systems", rule 2 | Contract tests |
| R12 | **The checks.** R1 to R11 are kept by checks in `Contract.Tests` that need no running bank. A check reports every failure it finds, not only the first, and each failure names the file by its path from the root and the place in it. The contract tests run every check on the real files and expect no failure. Each check is also proved against a case made to break it: a copy of the real files with one thing changed. | ADR 0006 point 67; SK roadmap, principle 4 | Contract tests |

### The frame

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R13 | **Where the code is.** The frame and the route table are in `Channels`. `Channels` uses the ASP.NET Core framework and declares no package. `BankApi` references `Channels`, and composes it: it adds what `Channels` registers and maps what `Channels` serves. `BankHost`, in `ServiceDefaults`, gets a way for a host to do both. `BankApi` holds no route and no rule of the contract. `BankWorker` composes a module when it has work of that module to run: from [CH2](ch2-the-channel-store-the-backend-port-and-intake.md) on it references `Channels` and composes its store, intake and the check `channels:feeds`, and maps no route of `Channels` (CH2 R48). | ADR 0001 points 5, 23 and 24; SK roadmap, section 7 row 5 | Architecture test (SK1 R7) for the reference; review |
| R14 | **What the frame answers.** Every request to a contract path is answered by the frame or by a route in it, whatever its method, except at the operator listener of [CH2](ch2-the-channel-store-the-backend-port-and-intake.md) R54: there a contract path answers `404` with no body, and the frame does not touch it (CH2 R55). A request to any other path is not touched by the frame: the health checks answer as before, and every other path answers `404` with no body, as SK3 R14 says. | ADR 0006 point 3 | Tests |
| R15 | **The order.** For a request to a contract path the frame does these in order, and stops at the first that answers. (1) It checks the credential (R19). (2) It looks for the route (R21). (3) It calls the route. Whatever answers, the response has the headers of R17, and is a result (R23) or an error (R18). | ADR 0006 points 33 and 45 | Tests |
| R16 | **The version in code.** `Channels` holds the landed version once, as a value that other code and the contract tests can read. It is the version in "Landed" of R2. The two are changed in one commit: the last behaviour commit of the item that built the version. | ADR 0006 points 13 and 14 | Contract tests |
| R17 | **Two headers on every response.** Every response to a contract path carries `MyBank-Contract-Version`, with the landed version of R16, and `Cache-Control: no-store`. That holds for a result and for every error, `unauthenticated` included, and for a request to a major version that is not served. | ADR 0006 points 12 and 31 | Tests; contract tests |
| R18 | **An error.** The status is one that R9 gives for the kind. The media type is `application/problem+json`. The body is an object with `status`, `kind`, `title` and `traceId`, and with `detail` when the frame or a route gave one. `status` is the status of the response. `title` is a fixed text for the kind, written once in `Channels`. There is no `type` and no other member. The body is valid under the schema `Error` in the closed reading. | ADR 0006 points 26, 36 and 39 to 41 | Tests; contract tests |
| R19 | **The credential comes first.** A request has a good credential when it has exactly one `Authorization` header, the header's value is the scheme `Bearer`, one space and a secret, and the secret is that of a live credential in the channel store. The scheme is compared without regard to letter case. How a secret is checked against the store, and what is logged and traced of it, is in [CH7](ch7-credentials-and-what-the-bank-reports.md) R10 to R14. Any other request to a contract path is answered `401`, `unauthenticated`, with the header `WWW-Authenticate: Bearer` and no `detail`. That is decided before the path is matched and before a byte of the body is read: a request with no good credential learns nothing else, not whether the path is a route. | ADR 0006 points 45 and 61 to 64; CH7 R10 | Tests |
| R20 | **No stand-in credential.** Until CH7, the credentials of the outward contract were configuration of `bank-api`, under `Channels:StandInCredentials`, and this rule gave their form and their check at the host's start. [CH7](ch7-credentials-and-what-the-bank-reports.md) R21 took them away: nothing reads that name, and a `bank-api` whose store holds no credential starts, says nothing about it, and answers every request to a contract path `unauthenticated`. No secret is in git, in a log entry or in a response, but for the one response that issues it (CH7 R20). | ADR 0006 point 62; CH7 R21 | Tests |
| R21 | **A path that is no route.** With a good credential, a request whose path matches no route of the route table is answered `404`, `unknownRoute`. That includes every path of a major version that is not served. A request whose path matches a route, with a method that no route of that path has, is answered `405`, `unknownRoute`, with an `Allow` header that lists the methods the path has. A path is matched whole, an empty segment counted as one: it is a route's when it has as many segments and each matches, a parameter by a segment that is not empty. So a path with an empty segment, at its start, in its middle or made by a `/` at its end, is no route ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R13). A method is compared exactly: `get` is no method that a path has, and its body is not read ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R14). | ADR 0006 points 21 and 43 | Tests |
| R22 | **A fault.** An exception that leaves a route, or the frame itself, is answered `500`, `internalError`, with no `detail`. The frame logs it once, at level `Error`, with the exception and the trace id of R24. Nothing of the exception is in the response: not its text, not its type, not a stack trace. When the response had already begun, the frame cannot change it: it logs the same and ends the connection, and the client holds a failure. A client that ends its request before it is answered, as one does whose own time limit has passed, makes no fault of the bank: the exception that this brings about is logged once, at level `Information`, with the trace id, and nothing is written. | ADR 0006 points 34, 38 and 41 | Tests |
| R23 | **A result.** What a route gives back as its result is written with the status `200` and the media type `application/json`. A document that a route gives back is written with the status `200` and the media type that the route gives, byte for byte ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R22). The frame writes no other `2xx` and no `3xx`. | ADR 0006 points 26 and 33 | Tests |
| R24 | **The trace id.** `traceId` is the trace id of the request, as the host's telemetry has it: 32 hexadecimal digits in lower case. A request that brings a well-formed `traceparent` header keeps the trace id of that header. The id is there whether or not the host sends telemetry anywhere. | ADR 0006 point 39; [../overview.md](../overview.md), section 4.1 | Tests |
| R25 | **The route table is public.** `Channels` gives, as part of its public interface, the method and the path of each route it maps. With CH1 the list is empty. A later item adds a route to the route table and nowhere else. A route also names its query parameters, and a route with the method `POST` the fields of its body, which the frame reads and holds against them ([CH4](ch4-payment-instructions.md) R9). It is given the corporate customer id of the caller ([CH7](ch7-credentials-and-what-the-bank-reports.md) R11), the values of the path's parameters, the query and the strings of the body, and it gives back a result, a document ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R22) or an error, which the frame writes ([CH3](ch3-the-statement-feed.md) R11, R13 and R14). The frame's own tests give the frame a route table of their own, and an answer of their own to who the caller is (CH7 R36). | ADR 0006 point 67 | Tests; contract tests |

### The contract tests

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R26 | **The project and its tools.** `Contract.Tests` is `tests/Contract.Tests/MyBank.Contract.Tests.csproj`. It reads the files of `docs/contracts/` from the repository, which it finds as SK1 R10 does. It reads the description with `Microsoft.OpenApi.YamlReader`: once as an OpenAPI document, for R5, and once as plain JSON, from which it takes the schemas as they are written. It checks a JSON value against a schema with `LateApexEarlySpeed.Json.Schema`, under JSON Schema 2020-12. It references `Testing`, for a database, and `Channels`, for R16 and R25 alone: it reads and writes JSON by the description and never through a type of `Channels`. | ADR 0006 points 67 and 68; ADR 0001 point 46 | Review |
| R27 | **Every response is checked.** A contract test calls `bank-api` over HTTP. It is part of the bank under test of [CH3](ch3-the-statement-feed.md) R29: `bank-api` and `bank-worker`, each started as a process of its own, as `Hosts.Tests` starts a host, on a test database, with a backend, and with credentials that it issued through the operator route (CH7 R37). Every response a contract test gets passes through one check before the test looks at it. The check fails unless: the status is `200` or one from `400` to `599`; the headers of R17 are there, and the version is the landed version of R2; with `200`, the media type is the one that the description gives for the operation that was called; with any other status, the media type is `application/problem+json`, the body is valid under `Error` in the closed reading, its `status` is the status of the response, and R9 gives that status for its `kind`; with `401` there is a `WWW-Authenticate` header, and with `405` an `Allow` header. The same check holds the body of each result to the schema of its route, in the closed reading (CH3 R33), and a result that is a document to ISO's schema of its message and to the paths that the description lists ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R31). | ADR 0006 points 25, 67 and 69 | Contract tests |
| R28 | **The routes and the description.** Every route of R25 is an operation of the description, with the same method and the same path. When the landed version is the described version, every operation of the description is also a route of R25. While the description is ahead, an operation without a route is no failure: its item is being built. | ADR 0006 points 14 and 67 | Contract tests |
| R29 | **Backends.** The contract tests that call `bank-api` run once for each backend that exists. Since CH3 there is one, `fineract`, reached through the test backend ([CH3](ch3-the-statement-feed.md) R30 and R36). There is no run against a `bank-api` with no backend. | ADR 0006 point 67; CH roadmap, section 8 | Contract tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R30 | **A credential for the local run.** The AppHost makes no credential of a corporate customer. A person lets a client in with the four requests of [../operator-routes.md](../operator-routes.md), the last of which issues a credential, and keeps its secret ([CH7](ch7-credentials-and-what-the-bank-reports.md) R41). Until CH7 the AppHost gave `bank-api` a stand-in credential, named `local`. | SK3 R18; CH7 R41 | By hand |
| R31 | **Documents.** The root `README.md` says: that `bank-api` serves the outward contract under `/v1/`, where the contract is described, and one request by hand that is answered `unknownRoute`; and how to run the contract tests. How a client gets a credential is [CH7](ch7-credentials-and-what-the-bank-reports.md) R42's to say. Until CH7 it also said how to read the stand-in credential of the local run, and which variable gave a host one without the AppHost. SK3 R14 and the test of it are changed as the table at the end of this spec says. | CH roadmap, section 9 | Review |

What these rules do not see:

- **The letter case of a path.** The description writes a path in lower case. ASP.NET Core matches a literal segment without regard to letter case, so `/V1/` is a contract path and a route answers under another case too. That is not promised, and a client that relies on it relies on nothing the contract says. It is so for a path alone: a method is compared exactly (R21).
- **What the HTTP server does to a path.** Kestrel decodes a path once and takes `.` and `..` out of it, also when they are encoded, before the frame sees it. So `/v1/accounts/../accounts/…` is a route's path by then. It leaves an encoded `/` as `%2F`, and gives the same for `%252F`: the frame cannot tell the two apart.
- **What the HTTP server refuses by itself.** A request line that cannot be read, a header section that is too large and the like are answered by Kestrel before the frame sees the request, with no error body. For a client that is a failure (ADR 0006 point 38). A proxy in front of the bank is CO1's.
- **Whether a text is true.** R8 checks that a field names an origin and an element. Whether the element is the right one, and whether a description says what the field means, is for review.
- **Whether a change is breaking.** Nothing compares the description with an earlier version (see "The choices the roadmap left").
- **A request's parameters and body.** CH1 reads neither. The description says how the bank reads them (ADR 0006 point 24); the code is CH3's and CH4's.
- **How often a client calls.** No limit is kept (ADR 0006 point 44).
- **A secret that is weak.** None is expected since CH7: the bank makes every secret itself, from 32 random bytes ([CH7](ch7-credentials-and-what-the-bank-reports.md) R8). Before that whoever configured a host made it, and nothing checked how.
- **What a response says besides the contract.** The server's own headers, `Server` and `Date` among them, are not part of the contract (ADR 0006 point 18).

## Routes and wire shapes

The contract is in [../contracts/v1/openapi.yaml](../contracts/v1/openapi.yaml), and that file is the source of truth. This section says what version `0.1.0` holds.

There is no route. Every request to a contract path gets an error.

| Request to a contract path | Status | Kind | Extra header |
|---|---|---|---|
| With no good credential | `401` | `unauthenticated` | `WWW-Authenticate: Bearer` |
| With a good credential | `404` | `unknownRoute` | |

Every response carries `MyBank-Contract-Version: 0.1.0` and `Cache-Control: no-store`.

The body of an error, as `application/problem+json`:

```json
{
  "status": 404,
  "kind": "unknownRoute",
  "title": "No such route in the contract.",
  "traceId": "0af7651916cd43dd8448eb211c80319c"
}
```

The error kinds and their statuses (R9), which are ADR 0006 point 43 with the two statuses this spec adds:

| Kind | Status | First served by |
|---|---|---|
| `invalidRequest` | `400`, `413`, `415` | CH3; `413` and `415` by CH4 |
| `unknownCursor` | `400` | CH3 |
| `unauthenticated` | `401` | CH1 |
| `unknownAccount` | `404` | CH3 |
| `unknownRoute` | `404`, `405` | CH1; `405` by the first route |
| `instructionIdReused` | `409` | CH4 |
| `internalError` | `500` | CH1 |
| `feedStopped` | `503` | CH3 |
| `unavailable` | `503` | CH4 |

The shared schemas of `0.1.0`: `Error`, `Id`, `BusinessDate`, `Instant`, `Text`, `Money` and `AccountNumber`. No route uses them yet, so no response of CH1 shows any but `Error`. They are checked as schemas, against values that must pass and values that must not (test list, R7).

CH1 adds no configuration to `bank-api`. The one setting that it added, the stand-in credentials, went with CH7 (R20).

## Test list

Tests are in three projects.

- `Contract.Tests` holds the checks of the contract's files (R1 to R12), and the contract tests that call `bank-api` (R27 to R29). A test of a check copies `docs/contracts/` to a folder of its own, changes one thing, and runs the check on the copy. It holds for whatever version and routes the real files have: it names no version of theirs, and adds its made-up routes beside the real ones (CH3 R37).
- `Channels.Tests` holds the tests of the frame. A test builds a small web program of its own, with the frame, a route table that the test gives it, and the test's own answer to who the caller is (CH7 R36), and calls it in process. The made-up routes are: `GET /v1/things`, which gives back a small object; `POST /v1/things`, which reads no body and gives back a small object; `GET /v1/things/{id}`; and `GET /v1/faults`, which throws. The credential check itself is tested against a test database (CH7, test list).
- `Hosts.Tests` holds the tests of a host that does or does not start.

### R1 to R4 The files and the versions

- The real files pass.
- A file `docs/contracts/notes.txt` is a failure. So is a folder `v2/` with no row in the table, and a row with no folder.
- A `README.md` without front matter, and one with the status `draft`, are failures.
- "Described" `0.2.0` with `info.version` `0.1.0` is a failure that names both. So is a changelog whose first heading is `0.0.9`.
- Headings `0.1.0` and then `0.2.0` are a failure: not newest first. So is a heading `0.1` and a heading `01.0.0`.
- "Landed" `0.2.0` with "Described" `0.1.0` is a failure. "Landed" `none` is not. "Landed" `0.0.1` with no such heading is.
- A version `2.0.0` in `v1/` is a failure.

### R5, R6 The document and its routes

A test that needs a route adds one to its copy: `GET /v1/accounts/{accountNumber}/things`, written as R6 says, with an example.

- The real description passes. So does the copy with the route.
- A route whose result is a document has tests of its own, with a made-up route of its own ([CH8](ch8-the-end-of-day-statement-as-camt-053.md), Test list, R29).
- `openapi: 3.0.3` is a failure. So is a `type` that the reader does not know, and a `$ref` to a schema that is not there, which the reader gives as a warning.
- A `$ref` to `other.yaml#/Thing` is a failure. So is a `servers` list, and a `webhooks` map.
- A path `/accounts` is a failure, and so is `/v2/accounts`.
- Each of these is a failure that names the operation: a method `put`; no `operationId`; the `operationId` of another operation; `GetThings`; a response `204`; no `default`; a `default` that is not the `$ref`; a `200` with `text/plain`; a `200` whose schema is written in place and not referred to; a `200` without the version header; a body that is not required; a path `/v1/Things`; a path `/v1/my_things`; a parameter in a header; a parameter named `account_number`; a `security` on the operation.

### R7, R8 Schemas and fields

- The real description passes.
- Each of these is a failure that names the schema: a keyword `oneOf`; a keyword `format`; `type: number`; `type: [string, 'null']`; a `required` that names a field the object does not have; a string field with neither `maxLength` nor `enum` nor `const`; a field that refers to `Text` and gives no `maxLength`; a field with both `enum` and `x-extensible-enum`.
- An object that the body of the made-up `POST` reaches, without `additionalProperties: false`, is a failure. So is one that it reaches through two `$ref`s.
- The schema of a `200` body with `additionalProperties: false` is a failure. So is `Error` with it.
- Each of these is a failure that names the field: `value_date`; no `description`; no `x-origin`; `x-origin: iso`; `iso20022` with no `x-iso20022`; an entry with no `element`; `bank` with an `x-iso20022`; a field `valueDate` that refers to `Instant`; a field `value` that refers to `BusinessDate`; a field `createdDateTime` that refers to `BusinessDate`; a field `account` that refers to `AccountNumber`.
- **The shared schemas, by value.** Each value is checked against its schema as the description has it.

  | Schema | Passes | Does not pass |
  |---|---|---|
  | `Money` | `10.50` NZD; `-0.01` USD; `0` JPY; `1050` JPY | the amount as a JSON number; `1e3`; `+1.00`; `010.50`; `.50`; `1,000.00`; the currency `nzd`; no currency; a third member |
  | `Id` | 32 hexadecimal digits; `A-1`; 35 characters | the empty string; 36 characters; `abc def`; `abc_def` |
  | `BusinessDate` | `2026-12-21` | `2026-12-21T00:00:00Z`; `21/12/2026`; `2026-1-5` |
  | `Instant` | `2026-12-21T01:02:03Z` | `2026-12-21T01:02:03+13:00`; `2026-12-21T01:02:03.5Z`; `2026-12-21 01:02:03Z` |
  | `Text` | `Te Whānau o Waipareira`; a text in kanji; a character outside the basic plane | the empty string; a tab; a line feed; U+2028; U+FFFE |
  | `AccountNumber` | `99-0001-0000045-000` | `9900010000045000`; `99-0001-0000045-00`; `99 0001 0000045 000` |
  | `Error` | each example of R10; one with a kind the description does not list; one with a member it does not have | no `traceId`; `status` as a string; `status` `200`; `detail` as `null` |

- A field that refers to `Text` with `maxLength: 5` takes five characters outside the basic plane and refuses six letters: a length is counted in code points (ADR 0006 point 58).
- **The closed reading.** Under it, `Error` refuses a kind that the description does not list, and a member that it does not have.

### R9 to R11 Error kinds, examples and names

- The real files pass.
- The nine kinds of `0.1.0` are in the real description, each with its statuses, and in their order among themselves. A kind that a later version adds is no failure: the test counts none (CH8 R29).
- A kind in `x-error-kinds` that `x-extensible-enum` lacks is a failure, and so is one the other way round, and the same kinds in another order. A status `200` is a failure. A kind with no status is.
- Without `examples/errors/unknownRoute.405.json`: a failure that names the file that is missing. With `examples/errors/unknownRoute.500.json`: a failure, since the kind has no such status. With `examples/errors/somethingElse.json`: a failure.
- An error example whose `kind` is not its file's is a failure. So is one whose `status` is not.
- An error example with a member `type` is a failure: the closed reading. One with no `traceId` is.
- With the made-up route: no folder `examples/getThings/` is a failure; a folder with only a request example is; a response example that lacks a required field is; a file `examples/getThings/Good.response.json` is; a folder `examples/getOthers/` is; a file `examples/getThings/notes.md` is.
- The word `fineract` in the description is a failure that names the file and the line. So is `MyWealth` in the changelog.
- Two things wrong at once give two failures.

### R14, R15, R17, R23 The frame: what it answers

Unless a test says otherwise, a request has a good credential.

- `GET /v1/things` answers `200`, with `application/json`, the small object, the version header with the version of R16, and `Cache-Control: no-store`.
- `POST /v1/things` answers `200`.
- `GET /alive` and `GET /health` answer as before, with no version header. `GET /` and `GET /things` answer `404` with no body and no version header.
- `GET /V1/things` is answered by the frame: with the version header.

### R18, R21 A path that is no route

- `GET /v1/nothing` answers `404`. The media type is `application/problem+json`. The body has `status` `404`, `kind` `unknownRoute`, a `title` and a `traceId`, and no other member. Both headers are there.
- `GET /v1` and `GET /v1/` answer `404`, `unknownRoute`.
- `GET /v2/things` and `GET /v0/things` answer `404`, `unknownRoute`, with the version header.
- `PUT /v1/things` answers `405`, `unknownRoute`, and `Allow` holds `GET` and `POST` and no other method. `POST /v1/things/7` answers `405`, and `Allow` holds `GET` alone.
- `DELETE /v1/nothing` answers `404`.
- Every body above is valid under `Error` in the closed reading.

### R19 The credential

- Each of these answers `401`, `unauthenticated`, with `WWW-Authenticate: Bearer`, both headers of R17, and a body with no `detail`: no `Authorization` header; `Authorization: Bearer` with nothing after it; a secret that was never issued; an issued secret with one character changed; an issued secret with a space and a character after it; the scheme `Basic`; two `Authorization` headers, the first of them good.
- `Authorization: bearer` and `BEARER`, with a good secret, are good.
- An issued secret with a space after it, and nothing more, is good: white space at the end of a header is no part of its value (RFC 9110, section 5.5), and the server drops it before the frame sees the header.
- With two live credentials, each is good. The whole list for the check is in CH7, "R10 to R13 The credential check".
- **The credential comes first.** With no good credential, each of these answers `401` and nothing else: `GET /v1/nothing`; `PUT /v1/things`; `GET /v2/things`; `GET /v1/faults`, whose route was not called; and `POST /v1/things` with a body of ten megabytes that is not JSON, of which the test saw no byte read.
- No response in any test above holds a secret that was sent or one that was issued.

### R20 No stand-in credential

In CH7, "R21, R22 The stand-in goes".

### R22, R24 A fault, and the trace id

- `GET /v1/faults` answers `500`, `internalError`, with both headers, no `detail`, and a body that is valid under `Error` in the closed reading. The body holds neither the text nor the type of the exception.
- The log has one entry of level `Error` for it, which holds the exception and the `traceId` of the body.
- A route that throws after it began to write its response: the client's read fails, and the log has the entry.
- A client that ends its request while the route is at work, and one whose connection breaks in the middle of its body: the log has no entry of level `Error`. For the first it has one of level `Information`, with the exception and a trace id.
- The `traceId` of an error is 32 hexadecimal digits in lower case, and two requests get two.
- A request with the header `traceparent: 00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01` gets that trace id in its error. One with a `traceparent` that is not well formed gets another, and an error as usual.
- With the test's OTLP endpoint: the span that the host sent for the request has the trace id of the body.

### R16, R25, R28 The version and the routes

- The version of R16 is the landed version of R2.
- **Proved on made-up lists**, so that the proofs hold whatever routes the real ones have. A route `GET /v1/things` with no such operation is a failure that names the route, whatever the versions are. An operation with no route is a failure when the landed version is the described one, and is none when the description is ahead. A route `POST /v1/things` against an operation `get` of that path is a failure.

### R27, R29 The contract tests against `bank-api`

- **The check of a response is proved** against responses that the test builds: one with no version header; one with another version; one without `no-store`; an error as `application/json`; an error whose body has a member the description does not have; one whose `status` is not the status of the response; `unknownRoute` with the status `400`; a `401` without `WWW-Authenticate`; a status `204`. Each is a failure.
- With no credential, `GET /v1/accounts` answers `401`, `unauthenticated`.
- With a wrong credential, the same.
- With the test's credential, `GET /v1/accounts` answers `404`, `unknownRoute`. So does `POST /v1/payments`, and `GET /v2/accounts`.
- Every response above passed the check of R27.

### R13, R14 The hosts

In `Hosts.Tests`, in place of the test "No other route" of SK3:

- `GET /` answers `404` with no body, for both hosts.
- `GET /v1/accounts` answers `404` with no body for `bank-worker`, and `401` with an error body for `bank-api`.

### R26, R30, R31

No automated test. R26 is for review. R30 and R31 are shown by hand, once, on a developer's machine:

1. `dotnet run --project src/AppHost` starts the bank. `aspire secret get` gives the secret of the credential `local`.
2. `curl -i http://localhost:14410/v1/accounts` answers `401`, with `WWW-Authenticate: Bearer`.
3. The same request with `-H "Authorization: Bearer <secret>"` answers `404`, with the body of "Routes and wire shapes" and `MyBank-Contract-Version: 0.1.0`.
4. The dashboard shows the trace of step 3 under the `traceId` of its body.
5. Stopped and started again, the secret is the same.
6. `git status` shows no new file, and no file of the repository holds the secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes, after every commit but a red one.

1. **Wiring: the projects.** `Contract.Tests` and `Channels.Tests` with no test. `Channels` gets the ASP.NET Core framework. The packages, and the solution.
2. **The files and the versions** (R1 to R4, and R12 for them). Red, then green. The production code of these three behaviours is the check; the red commit has the check's signature and its tests.
3. **The document, its routes, its schemas and its fields** (R5 to R8). Red, then green.
4. **Error kinds, examples and names** (R9 to R11). Red, then green.
5. **The frame answers** (R14, R15, R17, R18, R21, R23, R25, and R16 as a value in `Channels`). The frame takes every request as having a good credential until step 6. Red, then green.
6. **The credential** (R19, and R20's check of the configuration). Red, then green.
7. **A fault, and the trace id** (R22, R24). Red, then green.
8. **`bank-api` serves `0.1.0`** (R13, R16, R20 in the host, R27 to R29). `BankApi` references and composes `Channels`, `BankHost` gets the way to compose, and "Landed" in `docs/contracts/README.md` becomes `0.1.0`. The tests of `Hosts.Tests` change here, with SK3 R14. Red, then green.
9. **Wiring: the local run** (R30). The AppHost's credential, and the six steps shown by hand.
10. **Wiring: how to work** (R31). The root `README.md`.

Packages used: `Microsoft.OpenApi.YamlReader` and `LateApexEarlySpeed.Json.Schema` in `Contract.Tests`, and the four test packages of SK1 in both new test projects. Each is at its latest stable release when it is first committed. `Channels` and `BankApi` declare none.

Both tools were tried while this spec was written, on the description and the examples as they are: `Microsoft.OpenApi.YamlReader` 3.11.1 read the description as OpenAPI 3.1 with no error and no warning, and reported seven of eight faults made on purpose. The one it let pass was a document with neither `paths` nor `components`, which no rule here relies on it to find; `LateApexEarlySpeed.Json.Schema` 5.0.2 gave the outcome of the test list for every value of the table under R7 and R8, for the twelve examples, and for the closed reading. `JsonSchema.Net` 9.7.3 gave the same outcomes. It was not chosen: its package comes under an agreement that asks a maintenance fee of a user with revenue, and the other comes under a BSD licence.

CH1 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | `docs/contracts/` | Created: `README.md`, and `v1/` with the description at `0.1.0`, the changelog and the twelve examples of the error kinds. "Landed" is `none`. |
| With this spec | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | Section 7, rows 7 to 10: what this spec decides. The tracking table. |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. "Layout": `contracts/` holds the frame. |
| When this spec is accepted | [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), Amendments | Point 12: the header is `MyBank-Contract-Version`. Point 39: the title and RFC 9457's "should". Point 43: `413` and `415` with `invalidRequest`; `WWW-Authenticate` with `401` and `Allow` with `405`. Point 57: the `status` of an error is a number. Point 62: the stand-in. Point 67: the two tools, and that a test reads a response in the closed reading. "What is left open": the three things said from memory, as checked; the characters of a text; how an account is named; the check for breaking changes, left to the item that reaches `1.0.0`. |
| Step 8 | [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md) | R10: `BankApi` references `Channels`. R14: `bank-api` also answers every contract path, as CH1 R14 says, and its test. |
| Step 8 | `docs/contracts/README.md` | "Landed" is `0.1.0`. |
| Step 10 | Root `README.md` | What R31 lists. |
| When CH1 lands | [../README.md](../README.md), [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | "Current work", and the tracking table. |
