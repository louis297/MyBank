---
title: Configuration of a host
status: note
language: en
created: 2026-12-24
updated: 2026-12-30
related:
  - docs/guides/local-run.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
---

# Configuration of a host

What `bank-api` and `bank-worker` need when they are started without the AppHost. In the [local run](local-run.md) the AppHost gives them all of this.

A host starts from its configuration alone: environment variables, command-line arguments, and the `appsettings.json` of its own build output. It needs:

| Variable | Holds |
|---|---|
| `ConnectionStrings__Core`, `ConnectionStrings__Channels`, `ConnectionStrings__Payments` | One connection string for each module login (`mybank_core`, `mybank_channels`, `mybank_payments`), each with its password, all three to the same database. |
| `ASPNETCORE_URLS` | Where to listen, over plain HTTP, for example `http://127.0.0.1:14410`. |
| `Bank__TimeZone` | The id of the bank's time zone: `Pacific/Auckland`. It has no default: without it, or with an id that the machine has no rules for, the host does not start. Give both hosts of one bank the same. |
| `Core__Eod__StartTime` (optional) | The EOD start time: the time of day, in the bank's time zone, at which the new core's business date of the day before becomes due on the real calendar, as `HH:mm`, from `00:00` to `23:59`. Without it, `00:00`. Give both hosts of one bank the same. |
| `Core__Eod__Interval` (`bank-worker` only, optional) | The wait between two ticks of EOD, as `hh:mm:ss`, from `00:00:01` to `01:00:00`. Without it, ten seconds. A tick closes each business date of the new core that is due, or that an operator asked for, by a run of its own, so one tick may make many runs, and the wait begins when the last of them has ended. |
| `Operator__Url` (`bank-api` only, optional) | The address of the operator listener: one URL, `http://`, a host and a port, with nothing after it, for example `http://127.0.0.1:14412`. Its port is not one of `ASPNETCORE_URLS`. Only operator routes and the health checks are served there. Without it, `bank-api` serves no operator route, and says so once in its log. |
| `Operator__Credentials__<name>` (`bank-api` only) | The secret of the operator credential named `<name>`, which is the operator's name: 32 to 128 letters, digits, `-`, `.`, `_` or `~`. A name is 1 to 35 letters, digits or hyphens, and not `eod`, which is the name of the end-of-day run in the bank's records. With an operator listener and none, `bank-api` starts, logs a warning, and answers every operator route with `401`. |
| `Channels__Intake__Interval` (`bank-worker` only, optional) | The wait between two ticks of intake, as `hh:mm:ss`, from `00:00:01` to `01:00:00`. Without it, one minute. |
| `Channels__Intake__MaxConcurrentRuns` (`bank-worker` only, optional) | How many runs of intake go on at once in one `bank-worker`, a whole number from 1 to 32. It is the limit across ticks: a run that goes on for longer than one tick keeps its place, and the runs that later ticks ask for wait until one ends. Without it, 4. |
| `Channels__Intake__BusinessDateJumpLimit` (`bank-worker` only, optional) | By how many days the backend's business date may move on at once before the bank is held and an operator has to confirm the date, a whole number from 1 to 366. Without it, 5. |
| `Payments__Completion__Interval` (`bank-worker` only, optional) | The wait between two ticks of completion, which brings a payment instruction or a return instruction that has no answer yet to one, and a recall to its outcome, as `hh:mm:ss`, from `00:00:01` to `01:00:00`. Each is taken up no sooner than one such wait after it was recorded. Without it, one minute. |
| `Payments__Clearing__Interval` (`bank-worker` only, optional) | The wait between two ticks of clearing, which carries out the settlement windows that an operator asked for, as `hh:mm:ss`, from `00:00:01` to `01:00:00`. Without it, 10 seconds. |
| `Payments__Waiting__Limit` (optional) | How long a payment instruction, a return instruction, a recall or a credit of clearing may wait for the backend before `payments:waiting` counts it, as `hh:mm:ss`, from `00:00:01` to `1.00:00:00`, which is one day. Without it, five minutes. |
| `Backend__Name` (optional) | The backend behind the bank: `fineract`, `newcore` for the bank's new core, or empty for none. Give both hosts of one bank the same. Without it the host has no backend: `bank-worker` runs neither intake nor completion nor clearing, and `bank-api` answers every payment instruction, return instruction and recall with `503` `unavailable`. |
| `Fineract__BaseUrl` | The base address of Fineract's API, `http` or `https`, for example `http://127.0.0.1:14480/fineract-provider/api/v1`, with no user name, query or fragment. This and the next three are read only with the backend `fineract`, and then all four are needed. |
| `Fineract__Tenant`, `Fineract__User` | Fineract's tenant and user: 1 to 100 letters, digits, `-`, `.` or `_` each. |
| `Fineract__Password` | The password of that user, 1 to 200 characters. |
| `NewCore__SettlementAccounts__<currency>` | The settlement account of a currency, by its GL account number, for example `NewCore__SettlementAccounts__NZD` with `1010-NZD`: the GL account that every payment in that currency is booked against. The currency is its code, in capital letters. Read only with the backend `newcore`, and then one at least is needed. Give both hosts of one bank the same. The host does not ask whether the GL account exists: a booking against one that does not is tried again until it does, and each try logs an error. |
| `Channels__BackendWatch__Interval` (optional) | The wait between two questions for the backend's business date, as `hh:mm:ss`, from `00:00:01` to `01:00:00`. Without it, one minute. |
| `OTEL_EXPORTER_OTLP_ENDPOINT` (optional) | Where to send telemetry over OTLP, with `OTEL_EXPORTER_OTLP_PROTOCOL` and `OTEL_EXPORTER_OTLP_HEADERS` if needed. Without it, the host sends none. |

A host never holds the owner's or the administrator's connection string (`ConnectionStrings__Owner`, `ConnectionStrings__Admin`). Before it listens, it checks that the schema journal names exactly the scripts its build carries. It exits with `2` when its configuration is wrong, a credential, the operator listener, the backend, the bank's time zone, a setting of EOD, or a setting of intake, of completion, of clearing, of waiting work or of the backend watch outside its form included, with `1` when the check refuses or it cannot start, and with `0` when it is asked to stop.
