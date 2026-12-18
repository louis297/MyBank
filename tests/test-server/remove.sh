#!/usr/bin/env bash
# Removes the test server that start.sh made, and every database in it (SK2 R28).
set -euo pipefail

name="mybank-test-sqlserver"
if docker container inspect "$name" >/dev/null 2>&1; then
  docker rm --force --volumes "$name" >/dev/null
fi
