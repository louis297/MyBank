---
title: "Changelog of the outward contract, major version 1"
status: note
language: en
created: 2026-12-21
updated: 2026-12-22
related:
  - docs/contracts/README.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch3-the-statement-feed.md
---

# Changelog of the outward contract, major version 1

One entry for each version, newest first. Each names the roadmap item that brought it. Below `1.0.0` any version may break a client.

## 0.2.0

Brought by [CH3](../../features/ch3-the-statement-feed.md). The statement feed: the first route.

- The route `GET /v1/accounts/{accountNumber}/entries`, with the query parameters `cursor` and `limit`. A page holds at most 100 entries.
- The page, `EntryPage`: `entries`, `cursor`, `hasMore`, `statementBalance`, and `checkedDateTime`, the moment at which the bank last found the feed equal to its books.
- The statement entry, `Entry`. On every entry: `entryId`, `direction`, `amount`, `bookingDate`, `valueDate` and `kind`. Where the bank knows them: `endToEndId`, `counterparty`, `reference`, `returnOf` and `returnReason`.
- `direction` holds ISO 20022's codes `CRDT` and `DBIT`, and is closed. `kind` is open: `ordinary`, `interest`, `tax`. `returnReason` holds a code of ISO 20022's external code set for return reasons.
- The form of a cursor, `Cursor`: at most 200 characters.
- The rules of the feed, in the description's introduction: what a page and an empty page mean, that the same cursor leads to the same entries, how the statement balance of one page follows from the page before, and when a request gets `unknownAccount`, `unknownCursor` or `feedStopped`.
- No change to what `0.1.0` described.

## 0.1.0

Brought by [CH1](../../features/ch1-the-frame-of-the-outward-contract.md). The frame: what every route will share. No route yet.

- The header `MyBank-Contract-Version` on every response.
- How a credential is presented: a stand-in, a secret in the header `Authorization` with the scheme `Bearer`.
- The body of an error, and the nine error kinds with their statuses.
- The forms of values: `Id`, `BusinessDate`, `Instant`, `Text`, `Money` and `AccountNumber`.
- The rules for a client.
