---
title: "LG1: Fineract running locally"
status: accepted
language: en
created: 2026-12-19
updated: 2027-01-01
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/lg-legacy-bank.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/features/sk1-solution-and-reference-checks.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg3-the-generator.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/lg5-control-reports.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/features/mg4-the-extract.md
---

# LG1: Fineract running locally

The first item of the [LG roadmap](../roadmaps/lg-legacy-bank.md). It relies on [ADR 0001](../adr/0001-modules-and-hosts.md) points 43, 45, 47 and 48, and on [ADR 0003](../adr/0003-clock-and-business-date.md) point 11 for the tenant's time zone. It decides what [ADR 0001](../adr/0001-modules-and-hosts.md) point 43 and the Context of [ADR 0002](../adr/0002-database-and-schema-management.md) left to it.

## Summary

LG1 puts a Fineract on a developer's machine and gives the legacy tooling its first commands. The Fineract it starts is empty: it holds what Fineract's image brings, and no reference data, customer or account.

It adds:

- the `legacy/` folder, with a solution and build files of its own, the project `Tooling` and its test project;
- one more step in CI, which builds and tests that solution;
- the compose file: Fineract 1.16.1 and PostgreSQL 18.3, each pinned by digest;
- the local passwords, made at random and kept outside the repository;
- the tooling's client for Fineract's API, which tells an answer, a refusal and a failure apart;
- the tooling's command, with five verbs: `start`, `stop`, `remove`, `backup` and `restore`;
- the first live checks;
- `legacy/README.md`.

When LG1 has landed, the repository has these new files and folders:

```
legacy/
  README.md
  MyBank.Legacy.slnx
  Directory.Build.props
  Directory.Packages.props
  compose.yaml
  src/
    Tooling/MyBank.Legacy.Tooling.csproj
  tests/
    Tooling.Tests/MyBank.Legacy.Tooling.Tests.csproj
```

It makes the choices the roadmap left to it (LG roadmap, section 7):

| Row | Choice | Rule |
|---|---|---|
| 5 | How the three layers of tests are run, and what CI does. | R4, R5 |
| 6 | The compose file is started by a command of the tooling, and by nothing else. | R11, R22 |
| 7 | Fineract speaks plain HTTP locally. Its image takes that from its environment. SK3 R19 needs no exception. | R8, R9 |
| 16 | The passwords are made at random on the first start and kept in a file outside the repository. The passwords the image brings are replaced. | R12 to R14, R25 |
| 18 | The digests of both images. | R6 |

LG1 leaves these to later items:

- reference data, and the settings of Fineract that the bank relies on, the business date among them: LG2;
- switching Fineract's jobs off: LG4, by `open` ([LG4](lg4-advancing-the-business-date.md) R1). Until `open` has run, the scheduler runs Fineract's jobs at midnight by the system time, on a Fineract that holds no account. The scheduler itself is not stopped: a stop of it does not last when Fineract starts again;
- an `Idempotency-Key`, a second try after a conflict, and the reading of amounts and dates in Fineract's JSON: the items that first book something, LG2 and LG3;
- the bank's hosts reaching Fineract: CH2;
- a schedule of backups, and a published port for Fineract's database: the first item that needs one (see "What these rules do not see").

## Rules

Words used below.

- **The tooling** is the project `Tooling` and the command it builds.
- **Docker** is the `docker` program on the machine's `PATH`, with Compose as its `compose` subcommand. The tooling asks something of Docker by starting it as a process.
- **The compose file** is `legacy/compose.yaml`.
- **The database server** is the PostgreSQL that serves Fineract. **The two databases** are `fineract_tenants`, where Fineract keeps its tenants, and `fineract_default`, which holds everything of the one tenant the legacy bank uses.
- **The password store** is the file of R12.
- **The image's credential** is the user `mifos` with the password `password`: what Fineract's image starts with, and what everyone knows.
- **Ready**: Fineract is ready when its health route answers as R24 says.
- A call to Fineract's API ends in one of three ways. An **answer**: Fineract did what was asked. A **refusal**: Fineract understood the request and will not carry it out, and says why with an error code of its own. A **failure**: anything else. R16 says how they are told apart.
- An **error code** is the value of `userMessageGlobalisationCode` in a body Fineract sends.

### The folder and its solution

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | The legacy tooling has one solution, `legacy/MyBank.Legacy.slnx`. It lists every project file under `legacy/` and nothing else. A project is `legacy/src/<short name>/MyBank.Legacy.<short name>.csproj`, and its test project is `legacy/tests/<short name>.Tests/MyBank.Legacy.<short name>.Tests.csproj`. A folder holds at most one project file. A project's root namespace is the name of its assembly, so every namespace of the tooling begins with `MyBank.Legacy`. | ADR 0001 point 47 | Review |
| R2 | `legacy/` has shared build files of its own. `legacy/Directory.Build.props` sets what SK1 R4 sets, written again: the target framework `net10.0`, nullable reference types on, implicit usings on, warnings treated as errors. `legacy/Directory.Packages.props` keeps the package versions of the tooling (central package management). MSBuild takes the nearest file of each name, so the root's two files do not reach a project under `legacy/`, and neither file under `legacy/` imports or names a file outside it. The SDK is the one the root `global.json` pins: that is the only file outside `legacy/` that the tooling's build reads. | ADR 0001 points 47 and 48 | The build; the architecture test (SK1 R6 and R9) |
| R3 | `Tooling` is `legacy/src/Tooling/MyBank.Legacy.Tooling.csproj`, a console program. It references no project and declares no package: the base class library has the HTTP client, the JSON reader and the process start it needs. `Tooling.Tests` references `Tooling` and uses the four test packages of SK1, at the versions of `legacy/Directory.Packages.props`. Later items add to `Tooling`, or add a project beside it when the item's spec says so. | ADR 0001 points 45, 47 and 48 | Review |
| R4 | **Tests.** The tooling is tested in three layers. (1) Logic alone. (2) The client and the commands, against canned responses and a stand-in for Docker: no test of these two layers starts a container, opens a connection to another machine, or needs Fineract. (3) **Live checks**: tests that run against a real Fineract. They run only when the environment variable `MYBANK_LEGACY_TEST_FINERACT` holds the address Fineract listens at, such as `http://127.0.0.1:14480`. Without it each is skipped, and the test run says that it was skipped and why. A live check takes the password of the API user from the password store. A live check of LG1 writes nothing to Fineract. The live checks of [LG6](lg6-verifying-fineracts-behaviour.md), its behaviour checks, write: they run only when a second variable, `MYBANK_LEGACY_TEST_FINERACT_WRITES`, holds `yes` as well, and without it each is skipped with a reason that names it (LG6 R2). The variable `MYBANK_LEGACY_TEST_BANK` says which bank Fineract holds: `default`, or not set, for the default bank, and `migration` for the migration bank (MG6 R40). The live checks of LG1 run for both. A live check of one bank is skipped when Fineract holds the other, with a reason that names the variable, and any other value fails every live check. All three layers are in `Tooling.Tests`. | LG roadmap, principle 7 and section 7 row 5 | Tests; review |
| R5 | **CI.** After the bank's tests of its group, the group `rest` (SK1 R11) runs `dotnet test` in `legacy/`. It sets no `MYBANK_LEGACY_TEST_FINERACT` and starts no Fineract, so it runs the first two layers and skips the third. It fails when the build warns or a test fails. `dotnet test` at the root still builds and tests the bank alone (SK1 R1). | LG roadmap, section 7 row 5 | The workflow's own runs |

### The compose file

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R6 | **Images.** The compose file is the only one under `legacy/`. Its Compose project is named `mybank-legacy`, and it has two services, `db` and `fineract`. Each names its image by repository and digest, with the tag in a comment beside it. `db`: `postgres@sha256:7e32e9833a6fb1c92c32552794cb6ed569d51b445a54907d35fc112ef39684db`, which is `postgres:18.3`, the version Fineract 1.16.1's own compose file uses. `fineract`: `apache/fineract@sha256:697eb36d4ff4f5b7c3b86766c03303cb4ebd1bf35611e3a390297f3af84bac60`, which is `apache/fineract:1.16.1`. No other file of the repository names either image for use. A digest changes by a change to this rule, and the checks of LG6 are then run again. | LG roadmap, section 7 row 18 and principle 1 | Review |
| R7 | **The database server** is the service `db`, in the container `mybank-fineract-db`. It has one role, `fineract`, which is the server's administrator and the role Fineract connects as, with the database password of R12. Its files are in the named volume `mybank-fineract-db-data`, mounted at `/var/lib/postgresql`. It has a health check, `pg_isready`. It publishes no port: only Fineract's container reaches it, over the network of the Compose project. The compose file mounts no file of the repository into either container. | LG roadmap, item LG1 | By hand |
| R8 | **Fineract** is the service `fineract`, in the container `mybank-fineract`. It is started after `db` is healthy. Its settings are those of Fineract 1.16.1's own compose and environment files, with these differences. It connects to `fineract_tenants` and to `fineract_default` on `db`, as `fineract`. The one tenant has the identifier `default` and the time zone `Pacific/Auckland`. `FINERACT_SERVER_SSL_ENABLED` is `false` and `FINERACT_SERVER_PORT` is `8080`, so it serves plain HTTP. Its management routes are `health` and `info` only. The Spring profile `test`, which Fineract's own compose file switches on and Fineract's documentation rules out for real use, is not on. It has no remote-debug agent and no volume: what it writes to disk goes to a tmpfs at `/tmp`. The JVM's heap is at most 1 GiB. The image's own user and time zone (UTC) are kept. | ADR 0003 point 11; LG roadmap, principle 1 and section 7 row 7 | By hand; live checks for HTTP |
| R9 | **Port.** Fineract's API is published at `127.0.0.1:14480`, over plain HTTP, and nothing else of the two containers is published. The base address of the API is `http://127.0.0.1:14480/fineract-provider/api/v1`. The port is from the range of SK3 R19, which needs no exception. It is written once, in `Tooling`, which hands it to Compose (R11), and it is repeated in `legacy/README.md`, in the root `README.md` and in the table of SK3 R19. | SK3 R19; LG roadmap, section 7 row 7 | By hand |
| R10 | **Restart and memory.** Both services have the restart policy `unless-stopped`: when Docker starts again, after a reboot for one, both containers come back without the tooling, unless `stop` had stopped them. Fineract's container may use at most 2 GiB of memory and the database server's at most 1 GiB. | [../overview.md](../overview.md), section 4.7; LG roadmap, item LG1 | By hand |
| R11 | **What the compose file is given.** It takes two values from the environment of the process that runs Compose, and has a default for neither: `MYBANK_LEGACY_DB_PASSWORD` and `MYBANK_LEGACY_FINERACT_PORT`. It holds no password, and the repository holds no `.env` file. The compose file is started by the tooling and by nothing else: not by the AppHost, and not by hand. Started by hand without the two values, Compose refuses. | ADR 0001 point 43; LG roadmap, section 7 row 6 | By hand; review |

### Local passwords

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R12 | **The password store** is one JSON file, `mybank-legacy/passwords.json`, in the folder the operating system gives a user for application data (`~/.config` on Linux, unless `XDG_CONFIG_HOME` names another). It is outside the repository. It holds two passwords: `database`, of the role `fineract`, and `api`, of Fineract's user `mifos`. The tooling makes a password at random the first time it needs it, writes it to the store, and uses the same one from then on. It never replaces a password the store holds. On a system that has file modes, only the file's owner may read or write it. The operations of the tooling take the path of the store as a value, so that a test can use a folder of its own. The command always uses the path above. | LG roadmap, section 7 row 16; SK3 R18 | Tests |
| R13 | **A password** has 24 characters: upper-case letters, lower-case letters, digits and `-`, at least one of each of the four. It begins with a letter, and no character is the same as the one before it. It is drawn from the operating system's cryptographic random generator. Fineract 1.16.1 accepts it: the password policy that is active in the image asks for 12 to 50 characters, with an upper-case letter, a lower-case letter, a digit and a character that is neither a letter, a digit, `_` nor white space, and with no two equal characters in a row. It needs no quoting in a compose file, an HTTP header or JSON. | LG roadmap, section 7 row 16 | Tests; by hand for Fineract's policy |
| R14 | **Where a password may be.** In the password store. In the environment of a process the tooling starts, and so in the configuration Docker keeps of a container. In the body or the `Authorization` header of a request to Fineract. Nowhere else: not in a file of the repository, not in an argument of a process, and not in anything the tooling writes to its output, puts in the message of an exception, or keeps in a backup's manifest. | LG roadmap, item LG1 | Tests; review |

### The client

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R15 | **A request.** The client is given a base address, a tenant identifier, a user name and a password. Every request goes to a path below the base address and carries the header `Fineract-Platform-TenantId` with the tenant identifier, the user name and the password as HTTP basic authentication, and `Accept: application/json`. A request with a body sends it as `application/json`. The command gives the client the base address of R9, the tenant `default`, the user `mifos` and the store's `api` password. | LG roadmap, item LG1 | Tests |
| R16 | **Reading a response.** The client reads every response in this order, and the first case that fits holds. (1) A status from `200` to `299`: an answer, when the body is empty or JSON; with any other body, a failure of the kind **unexpected**. (2) The status `401`: a failure of the kind **credential refused**. (3) A status from `400` to `499` with a body that is a JSON object holding a text `userMessageGlobalisationCode`: a refusal. (4) Any other response: a failure of the kind **unexpected**. (5) No response, or none within the time limit of R18: a failure of the kind **unreachable**. Apart from cases 1 and 2, the status does not decide: a refusal is told from a failure by the error code, and one refusal from another by the error code alone. | LG roadmap, item LG1; [../roadmaps/README.md](../roadmaps/README.md), section 4, LG6 | Tests; live checks |
| R17 | **What a call gives back.** An answer gives the body, as JSON. A refusal gives the status, the error code at the top of the body, and for each entry of the body's `errors` that holds a text error code, that code and its `parameterName` (an entry with none is left out); it also gives Fineract's `defaultUserMessage` texts, for a person to read. A refusal is a value: the caller decides what it means, by its error codes. A failure is an exception, and carries its kind, the method and path of the request and, for the kind unexpected, the status. Neither holds a request body, an `Authorization` header, or a value from the `args` of an `errors` entry, in which Fineract repeats what it was sent. For a request whose body holds a password (R25), a refusal holds error codes and parameter names only, and the answer's body is not written anywhere: Fineract repeats the credential in it. | LG roadmap, item LG1; R14 | Tests |
| R18 | **No second try, and a time limit.** The client sends a request once. It does not try again after a refusal or a failure: the caller decides. A request that has no response within 60 seconds is a failure of the kind unreachable. The client does not interpret an answer's body, and it changes no amount or date in it. | LG roadmap, items LG1 and LG3 | Tests |

### The command

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R19 | **The command** is run as `dotnet run --project legacy/src/Tooling -- <verb>`. Its verbs are `start`, `stop`, `remove`, `load` ([LG2](lg2-reference-data.md) R11), `plan <business date>` ([LG3](lg3-the-generator.md) R20), `dirt <business date>` ([MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) R31), `book` ([LG3](lg3-the-generator.md) R21), `open` ([LG4](lg4-advancing-the-business-date.md) R3), `advance <business date>` ([LG4](lg4-advancing-the-business-date.md) R16), which takes the word `calculate-interest` after its date ([MG4](mg4-the-extract.md) R12), `rebuild` ([LG4](lg4-advancing-the-business-date.md) R18), `extend` ([MG8](mg8-the-parallel-run.md) R10), `corrupt` (MG6 R27), `report` ([LG5](lg5-control-reports.md) R20), `backup <folder>` and `restore <folder>`. `plan`, `dirt`, `book`, `open`, `rebuild`, `extend` and `corrupt` are told their bank by **input words** after these arguments, such as `migration` (MG6 R3). With none they mean the default bank. It exits with `0` when the verb was carried out, with `1` when it failed or was refused, and with `2` when the arguments are wrong, in which case it asked nothing of Docker or Fineract and wrote no file. `report` alone exits with `3`: it was made, and one of its checks differs (MG6 R36). On standard output it writes one line for each thing it did, or one line saying that nothing was changed. On standard error it writes why it stopped. It needs the .NET SDK and Docker with Compose. | LG roadmap, item LG1; SK2 R6 | Tests |
| R20 | **Where the command finds things.** It finds the folder `legacy/` by walking up from its own assembly to the folder that holds `MyBank.Legacy.slnx`, and uses the compose file there. It reads no configuration file and no environment variable of its own: which bank a verb means is said on the command line ([MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) R3). It hands Compose the two values of R11 with every call. `stop` and `remove` work when the password store is lost or was never made, and make no password. When Docker is missing or does not answer, the command says so and exits with `1`. | LG roadmap, section 7 row 6 | Tests; by hand |
| R21 | **Time and chance.** The tooling waits and measures a time limit through a `TimeProvider` that it is handed. The command hands in `TimeProvider.System`. It reads no clock for any other purpose: nothing it writes, a backup's manifest included, holds a time. It draws a random number only to make a password. Neither a time limit nor a local password is part of the bank, so principle 3 of the roadmap is kept: nothing LG1 puts into Fineract depends on the clock, and nothing but a password depends on chance. | LG roadmap, principle 3 | Tests; review |

### `start`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R22 | `start` brings Fineract up and waits until it can be used. It does three things in order: the database server (R23), Fineract (R24), the credential (R25). When one fails, nothing after it is done, and the command exits with `1`. Its last line of output is the base address of R9. | LG roadmap, item LG1 | Tests |
| R23 | **The database server.** `start` makes the passwords the store lacks (R12). It asks Compose to start `db` and to wait until it is healthy, for at most 120 seconds. Then it creates each of the two databases that the server does not have, empty and owned by `fineract`, by running PostgreSQL's own programs inside the database server's container. It drops nothing, and it changes no database that exists. | Fineract's image, which expects both databases to exist | Tests |
| R24 | **Fineract.** `start` asks Compose to start `fineract`. Then it asks `GET /fineract-provider/actuator/health`, with no credential, every 2 seconds, for at most 600 seconds: the limit is looked at between two tries, so a try that waits for its whole time limit (R18) can carry the wait past it. Fineract is ready when the answer has the status `200` and a JSON body whose `status` is `UP`. Any other response, and no response, means not yet. When the limit is reached the command fails: it says that Fineract did not become ready, and that `docker logs mybank-fineract` shows why. A first start, in which Fineract builds its tables, was seen to take about 125 seconds, and a later one about 80. | LG roadmap, item LG1 | Tests |
| R25 | **The credential.** `start` signs in as `mifos` with the store's `api` password (`POST /authentication`). (1) When Fineract accepts it, nothing more is done. (2) When Fineract refuses it, `start` signs in with the image's credential. When that is accepted, the image's passwords are replaced: `start` lists the users (`GET /users`); to every user but `mifos` it gives a password made at random for that user and kept nowhere (`PUT /users/{id}`); last, it gives `mifos` the store's `api` password; then it signs in with that password to see that it holds. (3) When Fineract refuses both, the command fails and says that Fineract's data were made with another password store, and that `remove` and then `start` give a Fineract the store fits. A run that stops in the middle of case 2 has not yet changed the password of `mifos`, so the next `start` finds case 2 again and does all of it again. | LG roadmap, section 7 row 16 | Tests; by hand |
| R26 | **A second `start` changes nothing.** On a Fineract that is ready and has the store's password, `start` makes no password, creates no database, changes no user, and writes that nothing was changed. After `stop`, or when Docker has brought the containers back by itself, `start` is also the command that waits until Fineract is ready. | LG roadmap, item LG1 | Tests |

### `stop` and `remove`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R27 | `stop` stops both containers and removes nothing. The volume and the password store stay. The containers stay stopped when Docker starts again, until the next `start`. | LG roadmap, item LG1 | Tests; by hand |
| R28 | `remove` removes both containers, the network of the Compose project and the volume `mybank-fineract-db-data`: the legacy bank is gone. It keeps the password store, so the next `start` builds an empty Fineract with the same passwords. It asks no question first: the bank is rebuilt, not kept. | LG roadmap, principle 2 | Tests; by hand |

### Backup and restore

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R29 | `backup <folder>` writes a backup of the two databases into a folder that it makes. The folder must not exist yet, or must be empty, and it must not lie inside the repository's working tree; otherwise the command is refused and nothing is written. The database server must be running and must have both databases. Fineract may be running or stopped, and is not stopped. Each database is dumped by `pg_dump`, in its custom format, run inside the database server's container, so that the program is of the server's version. The dump goes to `<folder>/<database>.dump`. When both dumps have succeeded, the manifest is written (R30), last. A folder with no manifest is not a backup. | ADR 0002, Context; LG roadmap, item LG1 | Tests; by hand |
| R30 | **The manifest** is `<folder>/backup.json`. It holds the number of its form (`1`); the two images, as the compose file names them; and for each dump its database, its file name, its size in bytes and the SHA-256 of its bytes. It holds no time, no password and no name of the machine. Its shape is under "Files", below. | R21, R14 | Tests |
| R31 | `restore <folder>` puts a backup back in place of whatever the two databases hold. First it checks the folder, and changes nothing until the check has passed: the manifest can be read and is of form `1`; it names exactly the two databases; each dump is there with the size and the hash the manifest gives; and the two images are the ones the compose file names now. Every problem is reported, not only the first. Then, in order: it stops Fineract's container, if there is one; it brings the database server up as `start` does (R23, without creating a database); for each of the two databases it ends the connections to it, drops it if it exists, creates it empty and loads the dump with `pg_restore`, which stops at the first error; and it goes on as `start` does from R24. A restore that fails while it loads leaves databases that are not a bank. The command says so, and the way on is another `restore`, or `remove`. | ADR 0002, Context; LG roadmap, principle 2 | Tests; by hand |
| R32 | **What a backup is.** It is every row of both databases at the moment of its dump: the whole legacy bank, the hashes of Fineract's users' passwords, and the database password in the form in which Fineract keeps it. So it is kept outside the repository and handed to no one, as a password is. Each dump is one consistent picture of its database; the two are taken one after the other, and `fineract_tenants` changes only while Fineract starts. A backup is restored on the two images it was made with (R31), and with the password store it was made with. With another store the restore ends in a Fineract that does not become ready (R24) or refuses the credential (R25, case 3), and the command fails as those rules say. A backup of the baseline is taken before anything but the command that builds the baseline has written to Fineract. | LG roadmap, principle 2 | By hand; review |

### Documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R33 | `legacy/README.md` says: what the legacy tooling is, and that it shares nothing with the bank; what the machine needs, and the memory the two containers were seen to use; the fifteen verbs of the command (`load` from [LG2](lg2-reference-data.md), `plan` and `book` from [LG3](lg3-the-generator.md), `open`, `advance` and `rebuild` from [LG4](lg4-advancing-the-business-date.md), `report` from [LG5](lg5-control-reports.md), `dirt` and `corrupt` from MG6, `extend` from [MG8](mg8-the-parallel-run.md)), the input words, and how long a first start takes; the address of Fineract's API, of its description (`/fineract-provider/fineract.json`) and of its Swagger UI; where the password store is, how to read a password from it, and that a lost store is put right by `remove` and `start`; what a backup holds and where not to put one; and how to run the tests, how to run the live checks, and how to run the behaviour checks of [LG6](lg6-verifying-fineracts-behaviour.md) (LG6 R66). The root `README.md` gets a short section that points to it, the row of port `14480` in its table, and a status line that no longer says bootstrap. | LG roadmap, item LG1 | Review |

What the tooling does to the database server, and what it does not. Principle 1 of the roadmap says that the legacy tooling reaches Fineract through its API and writes nowhere to its database. LG1 keeps that for Fineract's data: the tooling reads no table and writes no row. What it does is the work of whoever runs a database server: it creates the two databases empty before Fineract first starts (R23), dumps each whole (R29) and puts a dump back whole (R31). Fineract's own compose file does the first with a script the database image runs once; the tooling does it itself, so that no file of the repository is mounted into a container that outlives a checkout.

What this spec takes from Fineract as seen, and where it is checked again. Everything below was seen on the pinned image, through its API, while this spec was written.

- Fineract serves plain HTTP at the port it is given, and its health route answers as R24 says. Every `start` shows it.
- The image brings three users: `mifos` and `interopUser`, which both hold the role "Super user", and `system`, which holds none. A user who holds "Super user" can set the password of any user. The policy of R13 is the one that is active. Every `start` on an empty Fineract shows these, because R25 fails if one of them no longer holds.
- A wrong credential gets `401`, with a body of Fineract's own shape from `POST /authentication` and with one of another shape from any other route. A resource that does not exist and a path that does not exist both get `404`: the first with an error code, the second without. The live checks show these (R16).
- A refusal for a business reason, such as a withdrawal the balance does not cover, and the conflict Fineract answers to concurrent writes were seen in the informal check before the roadmap. LG1 makes neither happen. They are read by R16 as any refusal is, and the items that meet them say what each error code means: LG3, and LG6, which verifies them.

What these rules do not see:

- **Fineract's master password.** Fineract keeps the tenant's database password in `fineract_tenants`, encrypted under a master password that the image sets to a value everyone knows. LG1 leaves it. It protects nothing from someone who can already read that database, and the database publishes no port.
- **The first seconds.** Between the moment Fineract is ready and the moment R25 has replaced the passwords, the image's credential works, on the loopback interface only.
- **A password in Docker's keeping.** Whoever may ask Docker about a container on the machine can read its environment, and with it the database password (R14).
- **Why Fineract does not become ready.** The tooling sees only that the limit of R24 was reached. A database password that is not the store's and a Fineract that ran out of memory look the same to it; Fineract's log tells them apart.
- **A first start that is cut short.** On its first start Fineract builds its tables under a lock that it keeps in `fineract_default`. When its container is stopped before it is ready, by `stop`, by a restart of Docker or by anything else, the lock stays taken and the tables are half built. Every later start of Fineract waits for that lock (its log repeats `Waiting for changelog lock`), so it never becomes ready, and `start` fails as R24 says. Fineract does not release the lock itself, and the tooling does not write to Fineract's database to release it. The way on is `remove` and then `start`. This was seen on 2026-12-19, when a first start was followed by `stop` before it was ready.
- **Fineract's jobs.** They run by the system time until `open` switches them off ([LG4](lg4-advancing-the-business-date.md) R1). The scheduler is not stopped, and stays running.
- **A schedule of backups.** [../overview.md](../overview.md), section 4.7, expects Fineract's database to be backed up on a schedule. LG1 builds the command a schedule would run, and sets up no schedule: until something is connected that cannot follow a rebuild, the way back is to rebuild the baseline (principle 2). The schedule is for the item that first keeps data in Fineract which no rebuild can make again, which is expected in CX.
- **The layout of `legacy/`.** R1 is kept by review. The bank's architecture test checks only that no path leads into `legacy/` or out of it (SK1 R9).
- **The compose file itself.** It has no automated test, and CI does not start it. A change that breaks it shows when someone runs `start`.
- **A second machine.** The password store, the volume and a backup belong to one machine. Nothing here moves a legacy bank to another one.

### Files

The password store (R12):

```json
{
  "database": "Kf7-qLm2Xc9RtYb4Wn8ZpA3s",
  "api": "Tz4mB-n8Qc2LxVr7Hd9KwE5g"
}
```

A backup's manifest (R30):

```json
{
  "form": 1,
  "images": {
    "db": "postgres@sha256:7e32e9833a6fb1c92c32552794cb6ed569d51b445a54907d35fc112ef39684db",
    "fineract": "apache/fineract@sha256:697eb36d4ff4f5b7c3b86766c03303cb4ebd1bf35611e3a390297f3af84bac60"
  },
  "dumps": [
    { "database": "fineract_tenants", "file": "fineract_tenants.dump", "bytes": 23917, "sha256": "…" },
    { "database": "fineract_default", "file": "fineract_default.dump", "bytes": 1238947, "sha256": "…" }
  ]
}
```

## Routes and wire shapes

These are Fineract's routes and shapes, not the bank's. They are what Fineract 1.16.1 sent while this spec was written, and the canned responses of `Tooling.Tests` are made from them. Paths are below the base address of R9, except the health route.

| Request | Status | Body |
|---|---|---|
| `GET /fineract-provider/actuator/health` | `200` | `{"groups":["liveness","readiness"],"status":"UP"}` |
| `POST /authentication`, body `{"username":"mifos","password":"…"}`, accepted | `200` | An object with `"authenticated":true` and `"userId":1`. It also holds `base64EncodedAuthenticationKey`, which is the credential itself. |
| `POST /authentication`, refused | `401` | Fineract's error body, with the error code `error.msg.not.authenticated`. |
| Any other route, with a wrong credential | `401` | The other shape, below. |
| `GET /users` | `200` | An array, one object for each user, with `id` and `username`: `1` `mifos`, `2` `system`, `3` `interopUser`. |
| `PUT /users/{id}`, body `{"password":"…","repeatPassword":"…"}` | `200` | `{"officeId":1,"resourceId":1,"changes":{"password":true}}` |
| The same, with a password the policy does not accept | `400` | Fineract's error body: `validation.msg.validation.errors.exist` at the top, and one entry in `errors`. |
| `GET /users/999` | `404` | Fineract's error body: `error.msg.resource.not.found` at the top, and one entry in `errors`. |
| `GET /nosuchthing` | `404` | The other shape. |
| Any route, without the tenant header | `400` | The other shape. |
| A body that is not JSON | `400` | Fineract's error body: `error.msg.invalid.request.body` at the top, and no `errors`. |

Fineract's error body, here for the password the policy does not accept:

```json
{
  "developerMessage": "The request was invalid. This typically will happen due to validation errors which are provided.",
  "httpStatusCode": "400",
  "defaultUserMessage": "Validation errors exist.",
  "userMessageGlobalisationCode": "validation.msg.validation.errors.exist",
  "errors": [
    {
      "developerMessage": "Password must be 12 to 50 characters long, …",
      "defaultUserMessage": "Password must be 12 to 50 characters long, …",
      "userMessageGlobalisationCode": "validation.msg.user.password.does.not.match.regexp",
      "parameterName": "password",
      "args": [ { "value": "the password that was sent" }, { "value": "the policy's pattern" } ]
    }
  ]
}
```

| Field | What the client does with it |
|---|---|
| `userMessageGlobalisationCode`, at the top | The error code of the refusal. A body without it is not a refusal (R16). |
| `errors[].userMessageGlobalisationCode`, `errors[].parameterName` | Kept, in order. `errors` may be missing. |
| `defaultUserMessage`, at the top and in `errors[]` | Kept as text for a person, except for a request that holds a password (R17). |
| `errors[].args` | Never kept: Fineract repeats in it what it was sent. |
| `httpStatusCode`, `developerMessage` | Not read. The status is the one of the response. |

The other shape is what the framework under Fineract sends when a request does not reach Fineract's own code. It has no error code, so R16 reads it as a failure:

```json
{ "timestamp": "2026-12-19T07:20:05.523Z", "status": 401, "error": "Unauthorized", "path": "/fineract-provider/api/v1/users" }
```

## Test list

All tests are in `Tooling.Tests`.

- A test of the client, or of a command that calls Fineract, gives the client a handler of its own in place of the network. The handler answers each request with a **canned response**: a status and a body kept as a file of the test project, made from the shapes above. It records every request it was sent.
- A test of a command gives it a **stand-in for Docker**: it records what was asked of Docker, in order, with the arguments and the environment of each call, and gives back the exit code and the output the test chose. No test starts the real `docker`.
- A test that waits gives the tooling a `TimeProvider` of its own and moves the time itself. No test sleeps.
- A test that needs a password store or a backup uses a folder of its own, which it removes afterwards.

### R13 A password

- A thousand passwords each have 24 characters from the four kinds, at least one of each kind, a letter first, and no character equal to the one before it. Each matches the policy's pattern of Fineract 1.16.1, which the test holds as text.
- A thousand passwords are all different.
- Given a source of random numbers that would give two equal characters in a row, the password still has none.

### R12 The password store

- With no file, asking for `database` makes a password, writes the file, and gives the password back. Asking again gives the same one, and the file is unchanged.
- With a file that holds `database` alone, asking for `api` adds it and leaves `database` as it was.
- The folder is made when it is missing.
- On a system with file modes, the file can be read and written by its owner only.
- A file that cannot be read as the shape under "Files" is a failure that names the file and repeats none of its text. The file is left as it is.

### R15, R18 A request

- A request carries the tenant header, the basic authentication of the user and the password it was given, and `Accept: application/json`, and goes to a path below the base address.
- A request with a body sends it as `application/json`.
- After a refusal, and after a failure, the handler was sent one request and no more.
- A handler that never answers gives a failure of the kind unreachable once the test has moved the time by 60 seconds, and not before.
- A handler that fails to connect gives a failure of the kind unreachable.

### R16, R17 Reading a response

Each line is one canned response and what the client makes of it.

- `200` with a JSON body: an answer, with that body.
- `401` in the other shape: a failure, credential refused.
- `401` in Fineract's shape, with `error.msg.not.authenticated`: a failure, credential refused. The status decides before the error code.
- `404` with `error.msg.resource.not.found`: a refusal with that code, the status `404`, and one entry with its own code and the parameter `id`.
- `404` in the other shape: a failure, unexpected, with the status `404`.
- `400` with `validation.msg.validation.errors.exist`: a refusal with that code and one entry, `validation.msg.user.password.does.not.match.regexp` for the parameter `password`.
- `400` with `error.msg.invalid.request.body` and no `errors`: a refusal with that code and no entry.
- `400` in the other shape: a failure, unexpected.
- `403` and `409`, each with a body in Fineract's shape that the test makes up, with one error code each: two refusals that differ in their error codes. The same two bodies with their statuses exchanged give refusals with the same error codes as before.
- `500` with a body in Fineract's shape and an error code: a failure, unexpected. So is `503` with no body.
- `400` with a body that is not JSON, with a JSON array, and with an object whose `userMessageGlobalisationCode` is a number: each a failure, unexpected.
- The refusal made from the canned response of the password policy holds no text of an `args` value. Made for a request marked as holding a password, it holds no `defaultUserMessage` either.
- No failure and no refusal in any test above holds the password the client was given, or the body of the request.

### R19 to R21 The command

- With no verb, with a verb it does not know, with `backup` or `restore` and no folder, and with one argument too many, the command exits with `2` and names what is wrong. Nothing was asked of Docker, the handler was sent no request, and no file was written.
- When the stand-in for Docker says that the program cannot be started, `start` exits with `1` and says that Docker is missing.
- Every call the stand-in recorded, in every test of a command, has both values of R11 in its environment, and no argument of any call holds a password.
- `stop` and `remove`, run with no password store, exit with `0`, and no store was made.

### R22 to R26 `start`

Unless a test says otherwise, the stand-in for Docker succeeds at everything and lists no database, the health route answers `UP`, and Fineract accepts the store's password.

- **A first start.** With no password store: the store has both passwords afterwards. Docker was asked, in this order, to start `db` and wait for it, to list the databases, to create `fineract_tenants` and `fineract_default`, and to start `fineract`. The command exits with `0`, and its last line is the base address.
- **One database is there.** When the server lists `fineract_tenants`, only `fineract_default` is created. When it lists both, none is created.
- **The database server does not start.** When Compose fails to bring `db` up, the command exits with `1`, `fineract` was never started, and the handler was sent no request.
- **Waiting.** The health route gives no response twice, then `503` with `{"status":"DOWN"}`, then `UP`: the command went on after the fourth try, and 6 seconds of the test's time had passed.
- **Not ready in time.** The health route never answers `UP`: after 600 seconds of the test's time the command exits with `1`, names `docker logs mybank-fineract`, and has sent no request but those to the health route.
- **The store's password holds.** Fineract accepts the first sign-in: no user was listed and none was changed.
- **The image's passwords are replaced.** Fineract refuses the store's password and accepts the image's. The handler then saw, in this order: `GET /users`; one `PUT` for `system` and one for `interopUser`, each with a password that is of the form of R13, that differs from the other and from both passwords of the store; one `PUT` for `mifos` with the store's `api` password; and a sign-in with that password. The command exits with `0`.
- **Stopped in the middle.** The `PUT` for `interopUser` is a failure: the command exits with `1`, and no request changed `mifos`.
- **Neither password.** Fineract refuses both: the command exits with `1`, names `remove`, and no user was listed.
- **A second start.** With a store that has both passwords, a server that lists both databases, `UP` at the first try and the store's password accepted: the command writes that nothing was changed, the store's file is unchanged, and no database was created.
- In every test above, what the command wrote holds none of the passwords, the made-up ones of the canned sign-in included.

### R27, R28 `stop` and `remove`

- `stop` asks Compose to stop the services and asks for nothing that removes a container or a volume.
- `remove` asks Compose to remove the containers together with the volume. The password store is the same before and after.
- When Compose fails, each exits with `1` and repeats what Compose wrote.

### R29 to R32 Backup and restore

The stand-in for Docker plays `pg_dump` by giving back bytes the test chose, and records what `pg_restore` was sent.

- **A backup.** Into a folder that does not exist: the folder holds two dumps with the bytes the stand-in gave, and a manifest of the shape under "Files", with the images the stand-in's Compose named, and the right sizes and hashes. Fineract's container was not stopped.
- The manifest holds no time: two backups of the same bytes, made with the test's time an hour apart, have equal manifests.
- **Refused.** A folder that holds a file; a folder inside the working tree; a server that is not running; a server that lacks one of the two databases. Each exits with `1`, and nothing was written.
- **A dump fails.** `pg_dump` of the second database fails: the command exits with `1`, and the folder has no manifest.
- **A restore.** From the folder the first test made, Docker was asked, in this order: to stop `fineract`; to start `db` and wait; for each database to drop it, create it and run `pg_restore` with the bytes of its dump; and to start `fineract`. Then the command waited for the health route and signed in, and exited with `0`.
- **A folder that is not a backup.** No manifest; a manifest of form `2`; a manifest that names one database, or a third, or one of the two twice; a dump that is missing; a dump with one byte changed; a dump that is shorter; an image that differs from the one Compose names. Each exits with `1` and names the problem, and nothing was asked of Docker but the names of the images.
- Two things wrong with a folder are both reported.
- **A load fails.** `pg_restore` of the first database fails: the command exits with `1`, says that the databases are not a bank, did not load the second and did not start `fineract`.

### R4 Live checks

They run when `MYBANK_LEGACY_TEST_FINERACT` is set, against the Fineract that `start` brought up. Each uses the real client. None writes.

- The health route answers as R24 says.
- The store's `api` password signs in, and `GET /users` lists `mifos`.
- A sign-in with a password made for the check is a failure, credential refused. So is `GET /users` with that password.
- The image's credential is refused.
- `GET /users/2147483647` is a refusal with the status `404` and the error code `error.msg.resource.not.found`.
- `GET /nosuchthing` is a failure, unexpected, with the status `404`.
- A request sent without the tenant header, by a client the check builds for that, is a failure, unexpected.
- Without the variable, each of these is reported as skipped, with a reason that names the variable. This is seen in every run of CI.

### R1 to R3, R5 to R11, R33

No automated test. R1 to R3 are kept by the build and by review, and the bank's architecture test, run on the real repository, still finds no failure (SK1 R6, R9 and R10). R5 is shown by the workflow's first run with the new step. R33 is for review.

R6 to R11, and what the tests above cannot show of the commands, are shown by hand, once, on a developer's machine with Docker, with no container or volume of the names in R7 and R8 and no password store, and again by the closing demo of the roadmap:

1. `start` brings Fineract up and exits with `0`. The password store exists, and only its owner can read it. Fineract's log shows no error.
2. `docker ps` shows one published port, `127.0.0.1:14480`. A request over HTTPS to that port fails. The tenant's time zone, read by hand from `fineract_tenants`, is `Pacific/Auckland`.
3. The image's credential is refused. The store's `api` password signs in.
4. With `MYBANK_LEGACY_TEST_FINERACT` set, the live checks run and pass.
5. A second `start` says that nothing was changed, within a few seconds.
6. The memory each container uses is read from `docker stats` and written into [../overview.md](../overview.md), section 4.8, and into `legacy/README.md`.
7. `stop`, then a restart of Docker: neither container comes back. `start` brings both back, and what follows in step 8 is done on this Fineract.
8. Something is written through Fineract's API by hand, an office for one. `backup` to a folder outside the repository, `remove`, `restore` from that folder: Fineract is ready, the store's password signs in, and what was written is there.
9. A restart of Docker while both containers run: both come back without the tooling, and Fineract answers at the health route again.
10. `docker compose -f legacy/compose.yaml up`, run by hand with neither value of R11, is refused by Compose.
11. `remove`: no container and no volume of the names in R7 and R8 is left, and the password store is still there. `git status` shows no new file, and no file of the repository holds a password of the store.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. After every commit but a red one, the bank's tree builds and `dotnet test` passes at the root, and from step 1 on the same holds in `legacy/`.

1. **Wiring: the legacy solution** (R1 to R3). The folder, the solution, the two shared build files, `Tooling` with an entry point that exits with `2`, and `Tooling.Tests` with NUnit and no test.
2. **Wiring: CI** (R5). The new step of the workflow, with a run that passes. SK1 R11 gets its sentence in the same commit.
3. **A password** (R13). Red, then green.
4. **The password store** (R12). Red, then green.
5. **Reading a response** (R16, R17). The canned responses of "Routes and wire shapes" come in here. Red, then green.
6. **A request** (R15, R18). Red, then green.
7. **Wiring: the compose file** (R6 to R11). SK3 R19 gets its row and its sentence in the same commit.
8. **The command, `stop` and `remove`** (R19 to R21, R27, R28). The stand-in for Docker comes in here. Red, then green.
9. **`start`: the database server** (R22, R23). Red, then green.
10. **`start`: Fineract is ready** (R24). Red, then green.
11. **`start`: the credential** (R25, R26). Red, then green.
12. **`backup`** (R29, R30). Red, then green.
13. **`restore`** (R31). Red, then green.
14. **The live checks** (R4). Tests and no production code: they are written, shown to be skipped without the variable, and passed once against a Fineract that `start` brought up.
15. **Wiring: how to work** (R33). `legacy/README.md`, the root `README.md`, and the eleven steps shown by hand, with the memory seen in step 6 written into the overview.

Packages used: `NUnit`, `NUnit3TestAdapter`, `NUnit.Analyzers` and `Microsoft.NET.Test.Sdk` in `Tooling.Tests`, each at the version the bank's test projects use when step 1 is committed. `Tooling` uses none.

LG1 changes these documents. An `accepted` ADR is changed by an amendment (LG roadmap, principle 9), and an `accepted` spec in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../roadmaps/lg-legacy-bank.md](../roadmaps/lg-legacy-bank.md) | Section 7, rows 5, 6, 7, 16 and 18; principles 1 and 3, which name what R21 and the note on the database server say; the tracking table. |
| With this spec | [../glossary.md](../glossary.md) | The term "live check". |
| When this spec is accepted | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | Point 43: the Fineract container is started locally by the legacy tooling, from the compose file under `legacy/`, and never by the AppHost (R11, R22). Point 47 needs no amendment. |
| When this spec is accepted | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | Context: how Fineract's database is backed up is decided in R29 to R32. |
| Step 2 | [sk1-solution-and-reference-checks.md](sk1-solution-and-reference-checks.md) | R11: after the bank's tests, the job runs `dotnet test` in `legacy/` (R5). |
| Step 7 | [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md) | R19: the row of port `14480`, Fineract's API, in the table; and that this port is written once in the legacy tooling, not in the `AppHost` project. |
| Step 15 | [../overview.md](../overview.md) | Section 4.8: the memory Fineract and its database were seen to use. Section 4.7: Fineract's database is backed up by a command, and a schedule comes with the item that first needs one. |
| Step 15 | Root `README.md` | The section that points to `legacy/README.md`, the port, the status line. |
| When LG1 lands | [../README.md](../README.md), [../roadmaps/lg-legacy-bank.md](../roadmaps/lg-legacy-bank.md) | "Current work", and the tracking table. |
