---
title: "Changelog of the outward contract, major version 1"
status: note
language: en
created: 2026-12-21
updated: 2026-12-21
related:
  - docs/contracts/README.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
---

# Changelog of the outward contract, major version 1

One entry for each version, newest first. Each names the roadmap item that brought it. Below `1.0.0` any version may break a client.

## 0.1.0

Brought by [CH1](../../features/ch1-the-frame-of-the-outward-contract.md). The frame: what every route will share. No route yet.

- The header `MyBank-Contract-Version` on every response.
- How a credential is presented: a stand-in, a secret in the header `Authorization` with the scheme `Bearer`.
- The body of an error, and the nine error kinds with their statuses.
- The forms of values: `Id`, `BusinessDate`, `Instant`, `Text`, `Money` and `AccountNumber`.
- The rules for a client.
