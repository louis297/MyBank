#!/usr/bin/env bash
# Runs the tests of one group, for CI, which gives each group a runner of its own (SK1 R11).
#
#   tests/run-group.sh <contract|hosts|interest|payments|rest>
#
# A group names its test projects, and `rest` is every project under tests/*.Tests that no other group names, with
# the legacy tooling's tests. So a new test project is run without a change here. The groups are kept about
# equally long: move a project when one group takes much longer than the others.
#
# Builds the bank's solution, then runs the projects one after another, since they share one test server. A project
# that fails does not stop those after it.
set -euo pipefail

contract=(Contract Core.Accounts)
hosts=(Hosts Architecture SchemaApplicator)
interest=(Core.Interest)
payments=(Payments Core.Ledger)

cd "$(dirname "${BASH_SOURCE[0]}")/.."
group="${1:-}"
case "$group" in
  contract) projects=("${contract[@]}") ;;
  hosts) projects=("${hosts[@]}") ;;
  interest) projects=("${interest[@]}") ;;
  payments) projects=("${payments[@]}") ;;
  rest)
    projects=()
    named=" ${contract[*]} ${hosts[*]} ${interest[*]} ${payments[*]} "
    for folder in tests/*.Tests; do
      project="$(basename "$folder" .Tests)"
      [[ "$named" == *" $project "* ]] || projects+=("$project")
    done
    ;;
  *)
    echo "usage: tests/run-group.sh <contract|hosts|interest|payments|rest>" >&2
    exit 2
    ;;
esac

dotnet build

failed=()
for project in "${projects[@]}"; do
  dotnet test --no-build "tests/$project.Tests" || failed+=("$project.Tests")
done
if [ "$group" = rest ]; then
  (cd legacy && dotnet test) || failed+=("legacy")
fi

if [ "${#failed[@]}" -gt 0 ]; then
  echo "Failed: ${failed[*]}" >&2
  exit 1
fi
