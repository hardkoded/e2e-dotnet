#!/usr/bin/env python3
"""Reruns the tests that failed in a `dotnet test` run, once, and reports the ones that passed the second time.

Exits 0 only when every failed test ran again and passed. A run that failed for any other reason (a crash, a hang,
a project that did not run) stays failed.
"""
import glob
import re
import subprocess
import sys
import xml.etree.ElementTree as ET

NS = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
ABORTED = re.compile(r"Test Run Aborted|test run was aborted|error TESTRUN|error MSB|host process crashed", re.IGNORECASE)


def results(trx):
    """Yields (method's fully qualified name, outcome) for every result in a .trx file."""
    root = ET.parse(trx).getroot()
    names = {}
    for test in root.iterfind(".//t:UnitTest", NS):
        method = test.find("t:TestMethod", NS)
        owner = method.get("className").split(",")[0]
        name = method.get("name").split("(")[0]
        names[test.get("id")] = name if name.startswith(owner + ".") else f"{owner}.{name}"
    for result in root.iterfind(".//t:UnitTestResult", NS):
        yield names[result.get("testId")], result.get("outcome")


def main(log):
    with open(log, errors="replace") as output:
        if ABORTED.search(output.read()):
            sys.exit("Not retrying: the run was aborted, so some tests may not have run.")

    failed = {}
    for trx in glob.glob("**/TestResults/test-results.trx", recursive=True):
        names = {name for name, outcome in results(trx) if outcome == "Failed"}
        if names:
            failed[trx.split("/TestResults/")[0]] = names
    if not failed:
        sys.exit("Not retrying: the run failed, but no test is reported as failed.")

    still_failing = False
    for project, names in failed.items():
        query = "|".join(f"FullyQualifiedName~{name}" for name in sorted(names))
        code = subprocess.run(
            ["dotnet", "test", project, "--no-build", "-c", "Release", "--filter", query,
             "--blame-hang-timeout", "5m", "--logger", "trx;LogFileName=retry.trx"]).returncode
        try:
            rerun = list(results(f"{project}/TestResults/retry.trx"))
        except FileNotFoundError:
            rerun = []
        for name in sorted(names):
            outcomes = {outcome for ran, outcome in rerun if ran == name}
            if outcomes == {"Passed"}:
                print(f"::warning title=Flaky test::{name} failed, then passed on retry")
            else:
                print(f"::error title=Failed test::{name} did not pass on retry")
                still_failing = True
        still_failing = still_failing or code != 0
    sys.exit(1 if still_failing else 0)


if __name__ == "__main__":
    main(sys.argv[1])
