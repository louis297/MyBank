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

# A word from= in the place of the folder is a folder that was left out. One that has such a name is written ./from=…
if [ "$#" -lt 1 ] || [ "$#" -gt 2 ] || [ -z "$1" ] || [[ "$1" == from=* ]]; then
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

# The local bank (R6): the loopback addresses of the local run, and no argument and no variable names another.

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

# The settings of an extract (R9): the local legacy bank, and no variable names another.
# The control report is made of this bank too, and the legacy tooling reaches no other.
fineract_base_url='http://127.0.0.1:14480/fineract-provider/api/v1'
fineract_tenant='default'
fineract_user='mifos'
fineract_password=''

# No setting of the environment reaches a command of the run. Each command is given what its part gives it, and no more.
unset -v "${!ConnectionStrings__@}" "${!Fineract__@}" "${!Bank__@}" "${!Core__@}" "${!Migration__@}"

# How long the part reset waits for the hosts to stop, and to be healthy, in seconds (R10). The tests set a shorter time.
limit="${MYBANK_MOCK_RUN_WAIT:-120}"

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

# Whether the machine has a command. The lack of it is listed once.
has() {
  [[ " ${missing[*]} " != *" $1 "* ]]
}

look_at_the_machine() {
  local command
  for command in dotnet aspire curl jq sha256sum; do
    if ! command -v "$command" > /dev/null; then
      missing+=("$command")
      lack "There is no $command on the PATH."
    fi
  done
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
  local name
  for name in sqlserver-sa-password mybank-owner-password mybank-core-password mybank-channels-password mybank-payments-password operator-credential-local; do
    secrets[$name]="$(secret "$name")" || secrets[$name]=''
    if [ -z "${secrets[$name]}" ]; then
      lack "aspire secret get gives no value for Parameters:$name. The first start of the local bank makes it."
    fi
  done
}

# The password of Fineract's user: that one member of the password store of the legacy tooling (R9).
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
look_at_the_folder
if has curl; then look_at_the_hosts; fi
if has aspire; then look_at_the_secrets; fi
look_at_the_password_of_fineract
if ! [[ "$limit" =~ ^(0|[1-9][0-9]{0,5})$ ]]; then lack 'MYBANK_MOCK_RUN_WAIT is no whole number of seconds.'; fi

if [ "${#lacks[@]}" -gt 0 ]; then
  printf '%s\n' "${lacks[@]}" >&2
  exit 1
fi

# The folder and its log (R7, R8).

log="$folder/mock-run.log"
began="$EPOCHSECONDS"
(umask 077 && mkdir -p -- "$folder" && TZ=UTC printf 'run %s %(%Y-%m-%dT%H:%M:%SZ)T\n' "${to_run[0]}" "$began" >> "$log")

say() {
  printf '%s\n' "$1"
  printf '%s\n' "$1" >> "$log"
}

# The same, to standard error.
say_why() {
  printf '%s\n' "$1" >&2
  printf '%s\n' "$1" >> "$log"
}

# Work that an interrupt can end (R14). A command runs as a process group of its own, so that whatever it started ends with it.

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

migration_tool() {
  dotnet run --no-build --project src/Migration -- "$@"
}

part_report() {
  umask 077
  set -o noclobber
  dotnet run --no-build --project legacy/src/Tooling -- report > "$folder/control-report.txt"
}

part_extract() {
  export Fineract__BaseUrl="$fineract_base_url" Fineract__Tenant="$fineract_tenant" Fineract__User="$fineract_user" Fineract__Password="$fineract_password"
  migration_tool extract "$folder/extract"
}

part_profile() {
  migration_tool profile "$folder/extract" "$folder/profile.txt"
}

part_package() {
  migration_tool package "$folder/extract" "$folder/control-report.txt" 1 "$folder/package"
}

connection_string() {
  echo "Server=127.0.0.1,14433;Database=MyBank;User ID=$1;Password=${secrets[$2]};TrustServerCertificate=true"
}

# Stops or starts a host. The CLI writes colours into a file too, unless it is told not to.
host() {
  NO_COLOR=1 aspire resource "$1" "$2" --apphost src/AppHost
}

# Asks each host for a path, once a second, until it answers with a status.
until_both_answer() {
  local ends=$((EPOCHSECONDS + limit)) host
  for host in bank-api bank-worker; do
    until [ "$(status_of "${hosts[$host]}$1")" = "$2" ]; do
      if [ "$EPOCHSECONDS" -ge "$ends" ]; then
        echo "$host did not $3 within $limit seconds." >&2
        return 1
      fi
      sleep 1
    done
  done
}

# R10. The reset ends every connection to the database and drops it, so the hosts are stopped first.
part_reset() {
  host bank-worker stop || return
  host bank-api stop || return
  until_both_answer /alive 000 stop || return
  (
    export ConnectionStrings__Admin ConnectionStrings__Owner ConnectionStrings__Core ConnectionStrings__Channels ConnectionStrings__Payments
    ConnectionStrings__Admin="$(connection_string sa sqlserver-sa-password)"
    ConnectionStrings__Owner="$(connection_string mybank_owner mybank-owner-password)"
    ConnectionStrings__Core="$(connection_string mybank_core mybank-core-password)"
    ConnectionStrings__Channels="$(connection_string mybank_channels mybank-channels-password)"
    ConnectionStrings__Payments="$(connection_string mybank_payments mybank-payments-password)"
    dotnet run --no-build --project src/SchemaApplicator -- reset
  ) || return
  host bank-api start || return
  host bank-worker start || return
  until_both_answer /health 200 'become healthy' || return
}

# Sends a request of an operator, and ends the part unless the answer says that the thing is there as it was asked for. The
# credential goes to curl by a file that only this process has, and not by an argument, which every user of the machine could read.
post() {
  local what="$1" path="/operator/core/$2" body="$3" answer code outcome
  shift 3
  answer="$(request --max-time 60 -X POST -H @<(printf 'Authorization: Bearer %s\n' "${secrets[operator-credential-local]}") \
    -H 'Content-Type: application/json' --data-binary "$body" "http://127.0.0.1:14412$path")" || true
  code="${answer##*$'\n'}"
  answer="${answer%$'\n'*}"
  outcome="$(jq -r '.outcome // empty' <<< "$answer" 2> /dev/null)" || outcome=''
  if [[ "$code" != 2?? || -z "$outcome" || " $* " != *" $outcome "* ]]; then
    echo "$what: POST $path was answered $code: $answer" >&2
    exit 1
  fi
  echo "$what $outcome"
}

# The GL accounts of each currency (MG2 R32): the number, the name, the type, and whether accounts stand under it.
chart=(
  '1010|Settlement|asset|false'
  '2010|Customer deposits|liability|true'
  '2020|Interest payable|liability|false'
  '2030|Withholding tax payable|liability|false'
  '2040|Balances of closed accounts|liability|false'
  '5010|Interest expense|expense|false'
  '1090|Migration transit|asset|false'
)

# The products of a mock run (R12), and the request that opens the one that a line of products.jsonl names. A line that the
# table does not cover gives a text in the place of the request. The load holds every product to the package again (MG5 R14).
product_requests='
  {
    "SNZD": {currency: "NZD", name: "Savings account (NZD)", dormancyPeriodDays: 365},
    "SNZD-OLD": {currency: "NZD", name: "Savings account (NZD), earlier rate", dormancyPeriodDays: 365},
    "SUSD": {currency: "USD", name: "Savings account (USD)", dormancyPeriodDays: 365},
    "CNZD": {currency: "NZD", name: "Corporate account (NZD)", rate: "1.825"},
    "CUSD": {currency: "USD", name: "Corporate account (USD)", rate: "0.73"}
  }[.productCode] as $product
  | (.rate // $product.rate) as $rate
  | if $product == null then "The package names the product \(.productCode), which the table of this script does not have."
    elif .currency != $product.currency then "The package has the product \(.productCode) in \(.currency), and the table of this script in \($product.currency)."
    elif $rate == null then "The package names no rate for the product \(.productCode), and neither does the table of this script."
    else {
      productCode, name: $product.name, currency, glAccountNumber: "2010-\(.currency)", paysInterest: true,
      interestExpenseGlAccountNumber: "5010-\(.currency)", interestPayableGlAccountNumber: "2020-\(.currency)",
      taxPayableGlAccountNumber: "2030-\(.currency)", dayCount: "actual365",
      tiers: [{fromAmount: {amount: "0.00", currency}, annualRate: $rate}]
    } + ($product | with_entries(select(.key == "dormancyPeriodDays")))
    end'

# R11, R12. The whole package is looked at before the first request is sent.
part_reference_data() {
  local first_date products unknown currency row number name type subledger product
  first_date="$(jq -er '.asAt | strptime("%Y-%m-%d") | mktime + 86400 | strftime("%Y-%m-%d")' "$folder/package/control.json")" || exit 1
  products="$(jq -c "$product_requests" "$folder/package/products.jsonl")" || exit 1
  unknown="$(jq -r 'strings' <<< "$products")" || exit 1
  if [ -n "$unknown" ]; then
    echo "$unknown" >&2
    exit 1
  fi

  post "first-business-date $first_date" first-business-date "{\"firstBusinessDate\":\"$first_date\",\"calendarMode\":\"fastForward\"}" set alreadySet
  for currency in NZD USD; do
    post "ledger-currency $currency" ledger-currencies "{\"currency\":\"$currency\"}" kept alreadyKept
    for row in "${chart[@]}"; do
      IFS='|' read -r number name type subledger <<< "$row"
      post "gl-account $number-$currency" gl-accounts \
        "{\"glAccountNumber\":\"$number-$currency\",\"name\":\"$name ($currency)\",\"glAccountType\":\"$type\",\"currency\":\"$currency\",\"hasSubledger\":$subledger}" \
        opened alreadyOpen
    done
  done
  while IFS= read -r product; do
    [ -n "$product" ] || continue
    post "product $(jq -r .productCode <<< "$product")" products "$product" opened alreadyOpen
  done <<< "$products"
}

# R13. The two verbs of the bank's side are given the same settings, and the connection string of the module login alone.
settings_of_the_bank() {
  export ConnectionStrings__Core Bank__TimeZone=Pacific/Auckland
  export Migration__TransitAccounts__NZD=1090-NZD Migration__TransitAccounts__USD=1090-USD
  ConnectionStrings__Core="$(connection_string mybank_core mybank-core-password)"
}

part_load() {
  settings_of_the_bank
  migration_tool load "$folder/package"
}

part_reconcile() {
  settings_of_the_bank
  migration_tool reconcile "$folder/package" "$folder/reconciliation.txt"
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
  work "part_${part//-/_}" >&"$out" 2>&"$err" {out}>&- {err}>&- || status="$?"
  exec {out}>&- {err}>&-
  wait_for "$of_err" || true
  wait_for "$of_out" || true
  return "$status"
}

build() {
  dotnet build MyBank.slnx --nologo || return
  if [ "${to_run[0]}" = report ]; then
    dotnet build legacy/MyBank.Legacy.slnx --nologo || return
  fi
}

# The run (R14, R15).

trap interrupt INT TERM HUP

build_status=0
work build || build_status="$?"
say "build $((EPOCHSECONDS - began))"
if [ "$build_status" != 0 ] || [ -n "$interrupted" ]; then
  echo 'The build did not succeed, and no part was begun.' >&2
  exit 1
fi

for part in "${to_run[@]}"; do
  part_began="$EPOCHSECONDS"
  status=0
  carry_out "$part" || status="$?"
  case "$part $status" in
    *' 0' | 'report 3' | 'load 3' | 'reconcile 3') goes_on=yes ;;
    *) goes_on='' ;;
  esac
  if [ "$part" = report ] && [ -n "$goes_on" ]; then
    sum="$(sha256sum < "$folder/control-report.txt")"
    say "control-report ${sum%% *}"
  fi
  if [ "$part" = reset ] && [ "$status" != 0 ]; then
    # R10: said here, and not by the part, which an interrupt ends before it can say anything.
    say_why 'The part reset did not end, and the hosts may be stopped. Put the reason right, and start the local bank again.'
  fi
  say "part $part $status $((EPOCHSECONDS - part_began))"
  if [ -z "$goes_on" ] || [ -n "$interrupted" ]; then
    say "mock-run stopped $part $((EPOCHSECONDS - began))"
    exit 1
  fi
done

# The last part was the reconciliation, and its status is that of the run.
if [ "$status" = 0 ]; then
  say "mock-run passes $((EPOCHSECONDS - began))"
else
  say "mock-run fails $((EPOCHSECONDS - began))"
fi
exit "$status"
