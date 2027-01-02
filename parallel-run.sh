#!/usr/bin/env bash
# The parallel run (MG8): the same month of business in the local legacy bank and in the local bank on its new core, and a comparison of what each made of it.
#
#   ./parallel-run.sh <mock run> <folder> <last date> [from=<part>] [<input word>...]
#
# It follows a mock run that passed, whose folder is <mock run>, with nothing booked in either bank since. It runs six parts in order, and each writes into <folder>.
# With from=<part> it begins at that part, with the files of the folder as they lie. The input words name the bank that the legacy bank holds, as for the legacy
# tooling. It WRITES TO BOTH BANKS: the legacy bank is no baseline afterwards, and the way back is a restore or a rebuild of it, and a mock run.
#
# It exits with 0 when the comparison passes, 3 when it fails or the new core's own books differed, 1 when the run was refused or a part stopped it, and 2 when the
# arguments are wrong. docs/guides/migration-tool.md says what it needs and what to do when it stops.
set -euo pipefail

parts=(plans legacy extract figures forward compare)

# What each part reads in the folder of the run, and what it writes there (R3). What a run may find in the folder follows.
declare -A reads=(
  [figures]='extract'
  [forward]='plans'
  [compare]='plans legacy-figures.jsonl'
)
declare -A writes=(
  [plans]='plans'
  [extract]='extract'
  [figures]='legacy-figures.jsonl'
  [compare]='parallel-run.txt'
)

# The command line (R2).

usage() {
  {
    echo 'Usage: ./parallel-run.sh <mock run> <folder> <last date> [from=<part>] [<input word>...]'
    echo "The parts, in their order: ${parts[*]}"
  } >&2
  exit 2
}

# Whether a text is a date, written yyyy-MM-dd.
is_a_date() {
  [[ "$1" =~ ^([0-9]{4})-([0-9]{2})-([0-9]{2})$ ]] || return
  local year=$((10#${BASH_REMATCH[1]})) month=$((10#${BASH_REMATCH[2]})) day=$((10#${BASH_REMATCH[3]}))
  local days=(0 31 28 31 30 31 30 31 31 30 31 30 31)
  if ((year % 4 == 0 && (year % 100 != 0 || year % 400 == 0))); then days[2]=29; fi
  ((year > 0 && month >= 1 && month <= 12 && day >= 1 && day <= days[month]))
}

# A word from= in the place of a folder is a folder that was left out. One that has such a name is written ./from=…
if [ "$#" -lt 3 ] || [ -z "$1" ] || [ -z "$2" ] || [[ "$1" == from=* || "$2" == from=* ]] || ! is_a_date "$3"; then
  usage
fi
script="$(realpath -- "${BASH_SOURCE[0]}")"
mock_run="$(realpath -m -- "$1")"
named="$(realpath -ms -- "$2")"
folder="$(realpath -m -- "$2")"
last_date="$3"
shift 3

first=0
if [[ "${1:-}" == from=* ]]; then
  first=''
  for at in "${!parts[@]}"; do
    if [ "$1" = "from=${parts[at]}" ]; then
      first="$at"
    fi
  done
  if [ -z "$first" ]; then
    usage
  fi
  shift
fi
to_run=("${parts[@]:first}")

# The legacy tooling reads the input words. The word from= has one place, and behind it would be handed on as one of them.
words=("$@")
if [[ " ${words[*]} " == *' from='* ]]; then
  usage
fi
cd -- "$(dirname -- "$script")"

# The local bank (MG7 R6): the loopback addresses of the local run, and no argument and no variable names another.

declare -A hosts=([bank-api]='http://127.0.0.1:14410' [bank-worker]='http://127.0.0.1:14411')
declare -A secrets

# Sends one request, and writes the answer and then, on a line of its own, its status, which is 000 when there is none. It reads no
# configuration file, and goes through no proxy.
request() {
  curl -q -sS --noproxy '*' -w '\n%{http_code}' "$@" < /dev/null
}

status_of() {
  local answer
  answer="$(request --max-time 10 "$1" 2> /dev/null)" || true
  echo "${answer##*$'\n'}"
}

# A value of the secrets store of the AppHost. The CLI writes it in its last line.
secret() {
  aspire secret get "Parameters:$1" --apphost src/AppHost 2> /dev/null < /dev/null | tail -n 1
}

# The settings of an extract (MG7 R9): the local legacy bank, and no variable names another.
# The legacy tooling books this bank too, and reaches no other.
fineract_base_url='http://127.0.0.1:14480/fineract-provider/api/v1'
fineract_tenant='default'
fineract_user='mifos'
fineract_password=''

# No setting of the environment reaches a command of the run. Each command is given what its part gives it, and no more.
unset -v "${!ConnectionStrings__@}" "${!Fineract__@}" "${!Bank__@}" "${!Core__@}" "${!Migration__@}"

# What a run needs to find (R5). Every lack is gathered before one is said.

lacks=()
missing=()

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
    lack "$folder lies in a working tree of git ($tree). A parallel run writes the data of every customer: put it outside."
  fi

  if [ -e "$folder" ] && [ ! -d "$folder" ]; then
    lack "$folder is a file, and no folder."
  elif [ "${to_run[0]}" = plans ]; then
    if [ -d "$folder" ] && holds_anything "$folder"; then
      lack "$folder is not empty. A run from the part plans takes a folder that does not exist yet, or is empty."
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

# Whether the machine has a command. The lack of it is listed once.
has() {
  [[ " ${missing[*]} " != *" $1 "* ]]
}

look_at_the_machine() {
  local command
  for command in dotnet aspire curl jq date; do
    if ! command -v "$command" > /dev/null; then
      missing+=("$command")
      lack "There is no $command on the PATH."
    fi
  done
  if has date && [ "$(day_after 2026-12-31)" != 2027-01-01 ]; then
    missing+=(date)
    lack 'The date on the PATH takes no -d, by which the dates of a run are counted.'
  fi
}

day_after() {
  date -u -d "$1 + 1 day" +%F 2> /dev/null || true
}

# The mock run has to have passed, and its package says the day before the first date (R5, R9).
as_at=''
look_at_the_mock_run() {
  local control="$mock_run/package/control.json"
  if [ ! -e "$mock_run/reconciliation.txt" ]; then
    lack "$mock_run has no reconciliation.txt: it is the folder of no mock run that came to its end."
  elif [[ $'\n'"$(< "$mock_run/reconciliation.txt")"$'\n' != *$'\nresult passes\n'* ]]; then
    lack "$mock_run/reconciliation.txt does not say that the reconciliation passes. A parallel run follows a mock run that passed."
  fi
  if has jq; then
    as_at="$(jq -r '.asAt // empty' "$control" 2> /dev/null)" || as_at=''
    if ! is_a_date "$as_at"; then
      as_at=''
      lack "$control is not there, or does not say the day that the package is as at."
    fi
  fi
}

# R9. Each month that begins after the day as at, up to the last date, has its first day among the dates of the run.
look_at_the_last_date() {
  [ -n "$as_at" ] || return 0
  local payments=$((10#${last_date:0:4} * 12 + 10#${last_date:5:2} - 10#${as_at:0:4} * 12 - 10#${as_at:5:2}))
  if [[ ! "$last_date" > "$as_at" ]]; then
    lack "The last date $last_date is not after $as_at, the day that the package is as at."
  elif ((payments == 0)); then
    lack "No run ends on $last_date: no first day of a month lies after $as_at and up to it, and both banks pay interest on no other day."
  elif ((payments > 1)); then
    lack "No run ends on $last_date: $payments first days of a month lie after $as_at and up to it, and a run has one payment of interest to compare."
  fi
}

look_at_the_hosts() {
  local host
  for host in bank-api bank-worker; do
    if [ "$(status_of "${hosts[$host]}/alive")" != 200 ]; then
      lack "$host does not answer at ${hosts[$host]}/alive. Start the local bank: dotnet run --project src/AppHost -- --newcore"
    fi
  done
}

look_at_the_secrets() {
  secrets[mybank-core-password]="$(secret mybank-core-password)" || secrets[mybank-core-password]=''
  if [ -z "${secrets[mybank-core-password]}" ]; then
    lack 'aspire secret get gives no value for Parameters:mybank-core-password. The first start of the local bank makes it.'
  fi
}

# The password of Fineract's user: that one member of the password store of the legacy tooling (MG7 R9).
look_at_the_password_of_fineract() {
  local store="${XDG_CONFIG_HOME:-${HOME:-}/.config}/mybank-legacy/passwords.json"
  if [[ " ${to_run[*]} " != *' extract '* ]]; then
    return 0
  fi
  if has jq && [ -f "$store" ]; then
    fineract_password="$(jq -r '.api // empty' "$store" 2> /dev/null)" || fineract_password=''
  fi
  if [ -z "$fineract_password" ]; then
    lack "$store gives no password of Fineract's user. The first start of the legacy tooling makes it."
  fi
}

look_at_the_machine
look_at_the_mock_run
look_at_the_last_date
look_at_the_folder
if has curl; then look_at_the_hosts; fi
if has aspire; then look_at_the_secrets; fi
look_at_the_password_of_fineract

if [ "${#lacks[@]}" -gt 0 ]; then
  printf '%s\n' "${lacks[@]}" >&2
  exit 1
fi

# The folder and its log (R7).

log="$folder/parallel-run.log"
began="$EPOCHSECONDS"
(umask 077 && mkdir -p -- "$folder" && TZ=UTC printf 'run %s %(%Y-%m-%dT%H:%M:%SZ)T\n' "${to_run[0]}" "$began" >> "$log")

say() {
  printf '%s\n' "$1"
  printf '%s\n' "$1" >> "$log"
}

# Work that an interrupt can end (R8). A command runs as a process group of its own, so that whatever it started ends with it.

group=''
interrupted=''

interrupt() {
  interrupted=yes
  if [ -n "$group" ]; then
    kill -TERM -- "-$group" 2> /dev/null || true
  fi
}

# Waits until a process has ended, whatever signal comes meanwhile, and gives its exit status.
wait_for() {
  local status
  while :; do
    status=0
    wait "$1" 2> /dev/null || status="$?"
    kill -0 "$1" 2> /dev/null || return "$status"
  done
}

# Runs a command to its end, and gives its exit status.
work() {
  local status=0 tries
  set -m
  "$@" < /dev/null &
  group="$!"
  set +m
  if [ -n "$interrupted" ]; then interrupt; fi
  wait_for "$group" || status="$?"
  if [ -n "$interrupted" ]; then
    for ((tries = 0; tries < 100; tries++)); do
      kill -0 -- "-$group" 2> /dev/null || break
      sleep 0.1
    done
    kill -KILL -- "-$group" 2> /dev/null || true
  fi
  group=''
  return "$status"
}

# The parts (R3). Each is a function that runs in a shell of its own: what it exports reaches its own commands alone.

legacy_tooling() {
  dotnet run --no-build --project legacy/src/Tooling -- "$@"
}

migration_tool() {
  dotnet run --no-build --project src/Migration -- "$@"
}

# R13. One file for each date, from the day after the package is as at.
part_plans() {
  umask 077
  set -o noclobber
  mkdir -- "$folder/plans" || exit 1
  local date
  date="$(day_after "$as_at")"
  while [[ ! "$date" > "$last_date" ]]; do
    legacy_tooling plan "$date" "${words[@]}" > "$folder/plans/$date.txt" || exit "$?"
    date="$(day_after "$date")"
  done
}

# R10 to R12.
part_legacy() {
  legacy_tooling extend "last=$last_date" "${words[@]}"
}

part_extract() {
  export Fineract__BaseUrl="$fineract_base_url" Fineract__Tenant="$fineract_tenant" Fineract__User="$fineract_user" Fineract__Password="$fineract_password"
  migration_tool extract "$folder/extract"
}

part_figures() {
  migration_tool figures "$folder/extract" "$as_at" "$folder/legacy-figures.jsonl"
}

# The two verbs of the bank's side are given the connection string of the module login alone, and the settlement accounts go to the one that books (R16, R23).
settings_of_the_bank() {
  export ConnectionStrings__Core Bank__TimeZone=Pacific/Auckland
  ConnectionStrings__Core="Server=127.0.0.1,14433;Database=MyBank;User ID=mybank_core;Password=${secrets[mybank-core-password]};TrustServerCertificate=true"
}

part_forward() {
  settings_of_the_bank
  export Migration__SettlementAccounts__NZD=1010-NZD Migration__SettlementAccounts__USD=1010-USD
  migration_tool forward "$mock_run/package" "$folder/plans"
}

part_compare() {
  settings_of_the_bank
  migration_tool compare "$mock_run/package" "$folder/plans" "$folder/legacy-figures.jsonl" "$folder/parallel-run.txt"
}

# Carries one part out, and gives its exit status. What its commands write goes to the log too, as it comes, and each output
# to the same output of the script. The log has all of it before the next line is written there.
carry_out() {
  local part="$1" status=0 out err of_out of_err
  echo "== $part" >> "$log"
  exec {out}> >(exec tee -ai -- "$log")
  of_out="$!"
  exec {err}> >(exec tee -ai -- "$log" >&2)
  of_err="$!"
  work "part_$part" >&"$out" 2>&"$err" {out}>&- {err}>&- || status="$?"
  exec {out}>&- {err}>&-
  wait_for "$of_err" || true
  wait_for "$of_out" || true
  return "$status"
}

build() {
  dotnet build MyBank.slnx --nologo || return
  if [[ " ${to_run[*]} " == *' plans '* || " ${to_run[*]} " == *' legacy '* ]]; then
    dotnet build legacy/MyBank.Legacy.slnx --nologo || return
  fi
}

# The run (R8).

trap interrupt INT TERM HUP

build_status=0
work build || build_status="$?"
say "build $((EPOCHSECONDS - began))"
if [ "$build_status" != 0 ] || [ -n "$interrupted" ]; then
  echo 'The build did not succeed, and no part was begun.' >&2
  exit 1
fi

differed=''
for part in "${to_run[@]}"; do
  part_began="$EPOCHSECONDS"
  status=0
  carry_out "$part" || status="$?"
  case "$part $status" in
    *' 0') goes_on=yes ;;
    'forward 3' | 'compare 3') goes_on=yes differed=yes ;;
    *) goes_on='' ;;
  esac
  say "part $part $status $((EPOCHSECONDS - part_began))"
  if [ -z "$goes_on" ] || [ -n "$interrupted" ]; then
    say "parallel-run stopped $part $((EPOCHSECONDS - began))"
    exit 1
  fi
done

if [ -z "$differed" ]; then
  say "parallel-run passes $((EPOCHSECONDS - began))"
  exit 0
fi
say "parallel-run fails $((EPOCHSECONDS - began))"
exit 3
