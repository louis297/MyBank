# Agent rules (Claude Code)

This file is for agents working in the **MyBank** repository: a demo core banking system. Design lives in `docs/`. Do not copy specs or ADRs into this file.

## Language

- Chat may be in English, Chinese, or a mix of both. Reply in whichever language the user is using.
- Everything written to the repo is **English only**: docs, code, comments, test names, commit messages, and log or error text.
- When a design idea is discussed in Chinese, write it in English using the terms in `docs/glossary.md`. If no term fits, add one to the glossary in the same change.

## `docs/` and `local_docs/`

- **`docs/` is the only formal documentation.** Specs, ADRs, roadmaps, contracts, and the glossary live there, in English.
- **`local_docs/` is informal and git-ignored.** It holds discussion notes and drafts, in Chinese or English. Read it for context when useful, but it is never a build contract and never overrides `docs/`.
- When something in `local_docs/` is decided, write it into `docs/` in English (as a spec, ADR, roadmap, or glossary entry). Do not reference `local_docs/` paths from `docs/`, code, or commits: other clones do not have them.
- Until `docs/README.md` exists, the repo is in bootstrap: see the starter notes in `local_docs/`, if present.

## Docs tasks

When the user says it is a docs task ("It's a docs task", "docs only", "这是文档任务"), we are discussing design. The task stays in docs mode until the user says otherwise.

- Change files under `docs/` only. Do not change code, tests, `database/schema/`, `legacy/`, config, or CI.
- You may read code to check how something works now. Do not "fix" code that disagrees with a doc. Note it in the doc or tell the user.
- Follow the conventions in `docs/README.md`: front matter, `status`, glossary terms.
- Do not set a doc's `status` to `accepted` unless the user says so. `accepted` makes it a build contract.
- Commit each docs change as its own step. The TDD rules do not apply.

## What to implement

- Implement only **`accepted`** specs. The open work is named under "Current work" in `docs/README.md`.
- Work is planned as roadmaps (`docs/roadmaps/`), one open at a time. A roadmap item has a prefix id (`LG1`, `CH2`) and becomes one spec. Do not use the word "phase".
- `draft`, `review`, and `note` are not build contracts. Do not create tables, routes, or handlers from them.
- Schema truth is `database/schema/NNNN_*.sql`, applied by the schema applicator. Do not add EF migrations, and do not use `EnsureCreated` or `EnsureDeleted`.
- When code and an accepted doc disagree, change the code or the doc in the **same** change.
- New glossary terms land in `docs/glossary.md` in the same change.

Read order: `docs/README.md` → glossary → the open roadmap → the item's spec → ADRs only if needed.

## Boundaries that code must keep

- **Module references.** `Core.*` references none of `Channels`, `Payments`, `Backends.Fineract`, `Migration`. Only `Backends.Fineract`, the extract part of `Migration`, and `legacy/` may know anything about Fineract. `legacy/` references no project under `src/`. Test: after cutover, deleting `Backends.Fineract` and `legacy/` must need no change in `Core.*`.
- **Fineract is someone else's system.** Run it from the pinned official image. Do not fork it, patch it, or write to its database, except in the one spec that injects bad data on purpose.
- **The ledger only appends.** A posting is never updated or deleted. A correction is a new posting. Every posting balances per currency.
- **No system clock in business code.** Read the business date and the time through the clock abstraction (see the clock and business date ADR in `docs/adr/`).
- **The channel layer owns what it has sent.** Statement entry ids, sequence numbers and statement balances live in the channel store; payment ids and idempotency records live in the payments module's store. None of them lives only in a backend. A record that was served to a client never changes.
- **The outward contract comes first.** A change to a route or a wire shape starts in `docs/contracts/`, with its version and its contract tests, before any handler changes.
- **MyWealthV2 is another system.** This repo references no MyWealthV2 code, type, or table, and shares no library with it. What MyWealth needs from the bank is written in `docs/consumers/mywealth.md`. Do not change this repo to fit MyWealth beyond what that doc and an accepted spec say.

## Always commit each step

Create a git commit after every discrete step of work. Do not batch steps into one commit.

- Commit as soon as the step is done and verified, before starting the next step.
- Stage only the files that belong to that step.
- Use a short, factual commit message (`Add failing tests for …` then `Add …`).
- Never commit secrets, `.env` files, database dumps, or generated artifacts.
- If a step produced no file changes, skip the commit.
- Do not amend, rebase, or rewrite history unless the user explicitly asks.

**`master` only through a pull request.** Work on a branch, never directly on `master`. A change reaches `master` through a pull request, merged only after the `build-and-test` CI job has passed on its last commit. Never merge a pull request whose run failed or has not finished.

**Default process for a spec implementation task.** When the work is done, push its branch to GitHub and open a pull request. When `build-and-test` has passed on its last commit, merge the pull request to `master`.

A spec lists its **behaviour** commits. Split each behaviour into a red commit and a green commit, plus a refactor commit if the refactor changed files. The tree must **compile** after every commit.

## Test-first

For production code, work test-first.

1. **Red**: write the failing tests for one behaviour from the accepted spec. Run them and confirm they fail **on an assertion**, for the reason you expect. A compile error is not a valid red. The red commit may add signatures with bodies that throw `NotImplementedException`, so the tree compiles.
2. **Green**: write the minimum production code that makes those tests pass. Do not add behaviour the tests do not require.
3. **Refactor** (optional): only while green, with no new behaviour.

- One behaviour per cycle, not one test: write its happy path and its refusal cases together.
- Prefer the lowest test layer that can prove the behaviour: domain unit, then application, then functional or integration.
- Assert outcomes and invariants, not private details. For the ledger, assert the invariants too: postings balance, the subledger agrees with the GL.
- Do not make a failing test pass by weakening it unless the spec was wrong. If it was, fix the spec in the same change and tell the user.
- Bug fixes start with a test that reproduces the bug.
- Exempt from test-first: docs, config, CI, wiring with no logic, generated files, pure renames. Still build and run the affected tests before you commit.
- Which tests to run, and when:
  - **While iterating**: only the tests of the behaviour, with a filter.
  - **Before each green or refactor commit**: the whole of `Architecture.Tests`, of each test project the change touches, and of the test project of each part it changes, as the table below says. When in doubt, add the test projects of what references the changed part. This is not a full run.
  - **Once, before the pull request is opened**: every test project, with `dotnet test` at the root, and `dotnet test` in `legacy/` too if the branch changes anything there. A later push to the same pull request needs no full run of its own: CI runs every test on each push, and nothing is merged before it has passed.

  | Changed | Test projects |
  | --- | --- |
  | A project under `src/` or `tests/` that has a test project of its own | `<Project>.Tests` |
  | `Primitives`, `Platform`, `Backends.Port` or `Testing`, which the others build on | `<Project>.Tests`, and the test project of the module that the change is for. The others wait for the full run |
  | A build file at the root | Every test project |
  | `BankApi`, `BankWorker`, or how a host is composed or configured | `Hosts.Tests` |
  | A route, a wire shape, or `docs/contracts/` | `Contract.Tests` |
  | `database/schema/` | `SchemaApplicator.Tests`, and the test project of the module that owns the table |
  | `legacy/` | `dotnet test` in `legacy/` |

- For a run of more than one test project, set `MYBANK_TEST_SQLSERVER` in the same command, as `docs/guides/build-and-test.md` says. Without it each project starts a SQL Server container of its own.
- Keep what the tests write off the disk. Except for a very small run, such as a few tests of one project, use a test server whose files are on tmpfs: the one that `tests/test-server/start.sh` makes with `MYBANK_TEST_SQLSERVER_TMPFS=1`. The variable counts only when the container is made. A test server that you make yourself, in place of that one, is on tmpfs in the same way. CI never uses tmpfs.
- Automated tests do not need a running Fineract. The Fineract adapter is tested against canned responses in the wire shape Fineract documents. Runs against a real Fineract are manual or opt-in.
- The channel layer's contract tests must pass against every backend that exists.

## Stop and hand off (mandatory)

A **variant** is one distinct hypothesis about the cause, followed by a code change and a test run that still fails the same assertion.

After **3 variants** on the same failing assertion (or about 45 minutes on it):

1. **Stop.** Do not start a fourth approach. Do not weaken, skip, or delete the test.
2. **Revert** experimental patches that did not land in a good commit.
3. **End the turn** with the report below.
4. Do not resume that bug until the next message says to continue and names the allowed change.

```
## Stopped

- Task / item:
- Failing tests (exact names):
- Last good commit:

## What is true (do not re-prove)

## What we tried (do not retry)

| Variant | Change | Result |
| --- | --- | --- |

## Likely cause (one paragraph)

## What we will not touch

## Allowed next step (only after review)

- Files that may change:
- First command to run:
```
