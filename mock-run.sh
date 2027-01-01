#!/usr/bin/env bash
# The mock run (MG7): a whole migration, from the local legacy bank into the local bank, by one command.
#
#   ./mock-run.sh <folder> [from=<part>]
#
# It runs eight parts in order, and each writes into the folder. With from=<part> it begins at that part, with the files of
# the folder as they lie. It RESETS the local bank's database, without a question, and only reads the legacy bank.
#
# It exits with 0 when the migration reconciliation passes, 3 when it fails, 1 when the run was refused or a part stopped
# it, and 2 when the arguments are wrong. docs/guides/migration-tool.md says what it needs and what to do when it stops.
set -euo pipefail

parts=(report extract profile package reset reference-data load reconcile)

# What each part reads in the folder of the run, and what it writes there (R3). What a run may find in the folder follows.
declare -A reads=(
  [profile]='extract'
  [package]='extract control-report.txt'
  [reference-data]='package'
  [load]='package'
  [reconcile]='package'
)
declare -A writes=(
  [report]='control-report.txt'
  [extract]='extract'
  [profile]='profile.txt'
  [package]='package'
  [reconcile]='reconciliation.txt'
)

# The command line (R2).

usage() {
  {
    echo 'Usage: ./mock-run.sh <folder> [from=<part>]'
    echo "The parts, in their order: ${parts[*]}"
  } >&2
  exit 2
}

if [ "$#" -lt 1 ] || [ "$#" -gt 2 ] || [ -z "$1" ]; then
  usage
fi
first=''
for at in "${!parts[@]}"; do
  if [ "${2-from=report}" = "from=${parts[at]}" ]; then
    first="$at"
  fi
done
if [ -z "$first" ]; then
  usage
fi
to_run=("${parts[@]:first}")

script="$(realpath -- "${BASH_SOURCE[0]}")"
named="$(realpath -ms -- "$1")"
folder="$(realpath -m -- "$1")"
cd -- "$(dirname -- "$script")"

# What a run needs to find (R5). Every lack is gathered before one is said.

lacks=()

lack() {
  lacks+=("$1")
}

# The folder that a path lies in, or is, and that holds an entry named .git.
working_tree() {
  local at="$1"
  until [ -e "$at/.git" ] || [ -L "$at/.git" ]; do
    [ -n "$at" ] || return 0
    at="${at%/*}"
  done
  echo "${at:-/}"
}

holds_anything() {
  [ -n "$(shopt -s nullglob dotglob && echo "$1"/*)" ]
}

look_at_the_folder() {
  local tree part entry made=' '
  tree="$(working_tree "$named")"
  tree="${tree:-$(working_tree "$folder")}"
  if [ -n "$tree" ]; then
    lack "$folder lies in a working tree of git ($tree). A mock run writes the data of every customer: put it outside."
  fi

  if [ -e "$folder" ] && [ ! -d "$folder" ]; then
    lack "$folder is a file, and no folder."
  elif [ "${to_run[0]}" = report ]; then
    if [ -d "$folder" ] && holds_anything "$folder"; then
      lack "$folder is not empty. A run from the part report takes a folder that does not exist yet, or is empty."
    fi
  elif [ ! -d "$folder" ]; then
    lack "$folder does not exist. A run from a later part goes on with the files of an earlier run."
  else
    for part in "${to_run[@]}"; do
      for entry in ${reads[$part]:-}; do
        if [[ "$made" != *" $entry "* ]]; then
          [ -e "$folder/$entry" ] || lack "$folder has no $entry, which the part $part reads."
          made+="$entry "
        fi
      done
      for entry in ${writes[$part]:-}; do
        if [ -e "$folder/$entry" ]; then
          lack "$folder holds $entry, which the part $part writes. Nothing is written over: copy what the run reads into a new folder."
        fi
        made+="$entry "
      done
    done
  fi
}

look_at_the_folder

if [ "${#lacks[@]}" -gt 0 ]; then
  printf '%s\n' "${lacks[@]}" >&2
  exit 1
fi

(umask 077 && mkdir -p -- "$folder")
