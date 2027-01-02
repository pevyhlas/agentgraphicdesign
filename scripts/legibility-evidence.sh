#!/usr/bin/env bash
# Linux x64 evidence after the Release test build. Include process startup and native allocations.
set -euo pipefail
export LC_ALL=C
ulimit -c 0
test "$(uname -sm)" = "Linux x86_64"
assembly=tests/PV.AgentGraphicDesign.Core.Tests/bin/Release/net10.0/PV.AgentGraphicDesign.Core.Tests.dll
test -f "$assembly"
stats=$(mktemp)
trap 'rm -f -- "$stats"' EXIT
for scenario in pixels regions fonts bytes wrap wrap-over images image-over combined; do
    /usr/bin/time -o "$stats" -f '%e %M' timeout --kill-after=2s 60s \
        dotnet "$assembly" --legibility-evidence "$scenario"
    read -r seconds kib < "$stats"
    echo "$scenario: elapsed=${seconds}s peak=${kib}KiB"
    awk -v seconds="$seconds" -v kib="$kib" 'BEGIN {exit !(seconds > 0 && seconds <= 60 && kib > 0 && kib <= 2097152)}'
done
