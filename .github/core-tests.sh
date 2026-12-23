#!/bin/bash
# Runs Issun.Core's tests up to 4 times, as the owner asked on Dec 17, 2026: "ideally keep
# trying until it works". A failed try leaves a warning on the run, so a test that fails
# now and then still shows.
#
# Usage: bash .github/core-tests.sh WHERE, where WHERE names the machine in the warning,
# such as "the Mac".
where=$1
for try in 1 2 3 4; do
  dotnet test tests/Issun.Core.Tests/Issun.Core.Tests.csproj && exit 0
  echo "::warning::Issun.Core's tests failed on $where, try $try of 4."
done
exit 1
