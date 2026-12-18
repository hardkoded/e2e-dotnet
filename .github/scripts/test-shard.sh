#!/usr/bin/env bash
# Runs one shard of the VSTest projects. CI runs every shard; see the "test" job in ci.yml.
# Expects E2E.slnx to be built in Release.
set -euo pipefail

shard=${1:?usage: test-shard.sh core-1|core-2|nunit|rest}
filter='TestCategory!=RealModel&TestCategory!=AcpAgent'

# core-1 runs the E2E.Tests namespaces and classes that start with these letters. core-2 runs all the others,
# so a new one always lands in a shard. To rebalance, move letters and compare the shards' uploaded .trx files.
core1='' core2=''
for letter in A B C D E F G H I J K L; do
  core1+="${core1:+|}FullyQualifiedName~E2E.Tests.$letter"
  core2+="&FullyQualifiedName!~E2E.Tests.$letter"
done

# A failed test runs once more; retry-failed.py decides whether the shard passes.
run() {
  find . -path '*/TestResults/*.trx' -delete
  local log
  log=$(mktemp)
  if ! dotnet test "$1" --no-build -c Release --filter "$2" --blame-hang-timeout 5m --logger "trx;LogFileName=test-results.trx" 2>&1 | tee "$log"; then
    python3 -I .github/scripts/retry-failed.py "$log" "$2"
  fi
}

case $shard in
  core-1) run tests/E2E.Tests "($core1)&$filter" ;;
  core-2) run tests/E2E.Tests "$filter$core2" ;;
  nunit) run tests/E2E.NUnit.Tests "$filter" ;;
  rest)
    # Every other project, so a new test project runs without a change here. The TUnit projects run in their own step.
    cp E2E.slnx E2E.vstest.slnx
    dotnet sln E2E.vstest.slnx remove \
      tests/E2E.Tests/E2E.Tests.csproj \
      tests/E2E.NUnit.Tests/E2E.NUnit.Tests.csproj \
      tests/E2E.TUnit.Tests/E2E.TUnit.Tests.csproj \
      samples/E2E.TUnit.Sample/E2E.TUnit.Sample.csproj
    run E2E.vstest.slnx "$filter"
    ;;
  *)
    echo "unknown shard: $shard" >&2
    exit 2
    ;;
esac
