#!/usr/bin/env bash
# Runs CtsGate.cs on small run logs and checks that it passes the good ones and fails the bad ones.
set -euo pipefail

here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
echo 'Suite > known' >"$tmp/allowlist.txt"
wrong=0

# expect <exit code> <description> <passed> <failed> <log tree>, for a battery of 2 tests of which 1 must pass
expect() {
    local status=0
    printf '{"state":"finished","summary":{"total":2,"passed":%s,"failed":%s,"version":"2.0.0"},"log":%s}' \
        "$3" "$4" "$5" >"$tmp/log.json"
    dotnet run "$here/CtsGate.cs" -- "$tmp/log.json" --xapi 2.0.0 --floor 2 --min-passed 1 \
        --allowlist "$tmp/allowlist.txt" >"$tmp/output.txt" 2>&1 || status=$?
    if [[ $status == "$1" ]]; then
        echo "ok: $2"
    else
        echo "WRONG: $2: exit code $status, expected $1"
        cat "$tmp/output.txt"
        wrong=1
    fi
}

passed='{"title":"passes","status":"passed","tests":[]}'
known='{"title":"known","status":"failed","error":"Error: known","tests":[]}'
new='{"title":"new","status":"failed","error":"Error: new","tests":[]}'

expect 0 'every test passed' 2 0 '{"title":"","tests":[{"title":"Suite","tests":['"$passed,$passed"']}]}'
expect 0 'an allowlisted failure' 1 1 '{"title":"","tests":[{"title":"Suite","tests":['"$passed,$known"']}]}'
expect 1 'a failure outside the allowlist' 1 1 '{"title":"","tests":[{"title":"Suite","tests":['"$passed,$new"']}]}'
expect 1 'a failed after hook' 2 1 '{"title":"","tests":[{"title":"Suite","status":"failed","error":"Error: hook","tests":['"$passed,$passed"']}]}'
expect 1 'a reported failure without test details' 2 1 null
expect 1 'passed tests without test details' 2 0 null
expect 1 'a reported failure that no test detail names' 1 1 '{"title":"","tests":[{"title":"Suite","tests":['"$passed"']}]}'
exit "$wrong"
