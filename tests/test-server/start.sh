#!/usr/bin/env bash
# Starts the test server and keeps it running between test runs (SK2 R28). CI runs it once for a run (SK2 R30).
#
# Makes the container mybank-test-sqlserver if there is none, or starts it if it is stopped, and changes
# nothing else. Writes the server's connection string, and nothing else, to standard output: the value for
# MYBANK_TEST_SQLSERVER.
#
#   MYBANK_TEST_SQLSERVER_PORT   the port on 127.0.0.1, when the container is made (default 14330)
#   MYBANK_TEST_SQLSERVER_TMPFS  1 to keep the server's files in memory, and to let SQL Server use up to 16 GB
#                                beside them in place of 4 GB, when the container is made (SK2 R29)
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../.." && pwd)"
name="mybank-test-sqlserver"
image="$(head -n 1 "$root/database/sqlserver-image")"

if ! docker container inspect "$name" >/dev/null 2>&1; then
  port="${MYBANK_TEST_SQLSERVER_PORT:-14330}"
  # SQL Server's policy wants upper and lower case letters, digits and a symbol.
  password="Aa1!$(od -An -tx1 -N16 /dev/urandom | tr -d ' \n')"
  run_image="$image"
  memory_mb=4096
  storage=()
  if [ "${MYBANK_TEST_SQLSERVER_TMPFS:-}" = "1" ]; then
    # The pinned image with a library that lets SQL Server keep its files on tmpfs, at most 8 GB (SK2 R29).
    run_image="mybank-test-sqlserver-tmpfs:local"
    docker build --quiet --build-arg "SQLSERVER_IMAGE=$image" --tag "$run_image" "$here/tmpfs" >/dev/null
    memory_mb=16384
    storage=(--mount "type=tmpfs,destination=/var/opt/mssql,tmpfs-size=8g,tmpfs-mode=1777")
  fi
  docker run --detach --name "$name" \
    --env ACCEPT_EULA=Y \
    --env "MSSQL_SA_PASSWORD=$password" \
    --env "MSSQL_MEMORY_LIMIT_MB=$memory_mb" \
    --publish "127.0.0.1:$port:1433" \
    --restart unless-stopped \
    "${storage[@]}" \
    "$run_image" >/dev/null
elif [ "$(docker container inspect --format '{{.State.Running}}' "$name")" != "true" ]; then
  docker start "$name" >/dev/null
fi

password="$(docker container inspect --format '{{range .Config.Env}}{{println .}}{{end}}' "$name" | sed -n 's/^MSSQL_SA_PASSWORD=//p')"
port="$(docker port "$name" 1433/tcp | head -n 1 | sed 's/.*://')"
printf 'Server=127.0.0.1,%s;User ID=sa;Password=%s;TrustServerCertificate=True;Encrypt=True\n' "$port" "$password"
