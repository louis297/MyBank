# The legacy tooling

The legacy tooling runs and fills the legacy core, [Apache Fineract](https://fineract.apache.org/), on a developer's machine. Fineract is someone else's system: it runs from its pinned official image and is not forked or patched. The tooling reaches it from outside, through its API.

The tooling is not part of the bank. It has its own solution (`MyBank.Legacy.slnx`), its own build files and its own tests, and it shares nothing with the projects under `src/` and `tests/`: no reference leads into this folder or out of it. After cutover this folder is deleted, and nothing else changes.

Its design is in [`docs/roadmaps/lg-legacy-bank.md`](../docs/roadmaps/lg-legacy-bank.md) and, for what is here now, [`docs/features/lg1-fineract-running-locally.md`](../docs/features/lg1-fineract-running-locally.md).

## What the machine needs

- The .NET SDK that the root [`global.json`](../global.json) names.
- Docker with Compose (`docker compose`).
- Memory: on an empty Fineract, Fineract was seen to use about 1.2 GB and its PostgreSQL about 0.1 GB. Their containers are limited to 2 GiB and 1 GiB.

## The command

Run from the repository root:

```sh
dotnet run --project legacy/src/Tooling -- start
dotnet run --project legacy/src/Tooling -- stop
dotnet run --project legacy/src/Tooling -- remove
dotnet run --project legacy/src/Tooling -- backup <folder>
dotnet run --project legacy/src/Tooling -- restore <folder>
```

| Verb | What it does |
|---|---|
| `start` | Makes the local passwords if there are none, starts the database server and creates Fineract's two databases if they are missing, starts Fineract and waits until it is ready, and replaces the passwords Fineract's image starts with. Its last line is the address of the API. Run on a Fineract that is already up, it changes nothing and says so. |
| `stop` | Stops both containers. The data and the passwords stay. The containers stay stopped, also after a restart of Docker, until the next `start`. |
| `remove` | Removes both containers, their network and the volume `mybank-fineract-db-data`: the legacy bank is gone. It asks no question. The passwords stay, so the next `start` builds an empty Fineract with the same ones. |
| `backup <folder>` | Dumps both of Fineract's databases into a new or empty folder outside the repository, with a manifest. Fineract keeps running. |
| `restore <folder>` | Checks a backup, then puts both databases back from it, in place of what they hold, and starts Fineract again. |

The command exits with `0` when it did what was asked, `1` when it failed or was refused, and `2` when the arguments are wrong. It writes a line for each thing it did, and why it stopped.

A first `start` takes about two and a half minutes, most of it Fineract building its tables. A `start` after `stop` takes about a minute and a half. A `start` on a Fineract that is already up takes a few seconds.

Let the first `start` finish, until its last line is the address of the API. If Fineract is stopped while it builds its tables (by `stop`, a restart of Docker or of the machine), it is left with half its tables and a lock it never releases, and it does not become ready again: its log (`docker logs mybank-fineract`) repeats `Waiting for changelog lock`. Run `remove` and then `start`.

While both containers run, Docker brings them back after a restart of Docker or of the machine, without the tooling. `start` is also the command that waits until Fineract is ready again.

The compose file, [`compose.yaml`](compose.yaml), is started by the tooling and by nothing else. Started by hand, Compose refuses: it needs two values that only the tooling hands it.

## Fineract

| What | Address |
|---|---|
| The API | <http://127.0.0.1:14480/fineract-provider/api/v1> |
| Its description | <http://127.0.0.1:14480/fineract-provider/fineract.json> |
| The Swagger UI | <http://127.0.0.1:14480/fineract-provider/swagger-ui/index.html> |
| The health route | <http://127.0.0.1:14480/fineract-provider/actuator/health> |

Port `14480` is on the loopback interface only, over plain HTTP. A request to the API carries the header `Fineract-Platform-TenantId: default` and HTTP basic authentication as the user `mifos`:

```sh
curl -u "mifos:$(jq -r .api ~/.config/mybank-legacy/passwords.json)" \
  -H 'Fineract-Platform-TenantId: default' \
  http://127.0.0.1:14480/fineract-provider/api/v1/offices
```

The tenant's time zone is `Pacific/Auckland`. Fineract's database server publishes no port.

## The local passwords

The password store is `~/.config/mybank-legacy/passwords.json` (`$XDG_CONFIG_HOME/mybank-legacy/passwords.json` when that is set), outside the repository, and only its owner can read it. It holds two passwords, made at random by the first `start`:

- `database`: the password of the database role `fineract`;
- `api`: the password of Fineract's user `mifos`.

To read one: `jq -r .api ~/.config/mybank-legacy/passwords.json`.

Fineract's image starts with passwords that everyone knows. The first `start` gives `mifos` the store's `api` password, and every other user a password made at random and kept nowhere.

If the store is lost, Fineract's data no longer fit it, and `start` says so. Run `remove` and then `start`: that builds an empty Fineract with a new store.

## Backups

A backup is a folder with one dump of each of Fineract's databases (`fineract_tenants.dump`, `fineract_default.dump`) and a manifest, `backup.json`, which holds the images it was made with and the size and SHA-256 of each dump. A folder with no manifest is not a backup.

A backup holds every row of the legacy bank, the hashes of Fineract's users' passwords, and the database password in the form in which Fineract keeps it. Keep it as you keep a password: outside the repository (`backup` refuses a folder inside it), and handed to no one. It is restored on the same two images, and with the same password store, that it was made with.

`restore` checks the folder whole before it changes anything, and reports every problem it finds. If a load fails half way, the databases are not a bank: run `restore` again, or `remove`.

## Tests

```sh
cd legacy
dotnet test
```

No test needs Docker or Fineract: the client and the command are tested against canned responses and a stand-in for Docker. CI runs these in the job `build-and-test`.

The live checks run against a real Fineract, and only when `MYBANK_LEGACY_TEST_FINERACT` names the address it listens at. Without it they are reported as skipped. They write nothing to Fineract.

```sh
dotnet run --project legacy/src/Tooling -- start
cd legacy
MYBANK_LEGACY_TEST_FINERACT=http://127.0.0.1:14480 dotnet test
```
