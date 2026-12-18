#!/usr/bin/env python3
"""Reruns the tests that failed in a `dotnet test` run, once, and reports the ones that passed the second time.

Exits 0 only when every failed test ran again and passed. A run that failed for any other reason (a crash, a hang,
a cleanup error, a project that did not run) stays failed.

usage: retry-failed.py LOG FILTER
"""
import glob
import re
import subprocess
import sys
import xml.etree.ElementTree as ET

NS = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
ABORTED = re.compile(r"Test Run Aborted|test run was aborted|error TESTRUN|error MSB|host process crashed", re.IGNORECASE)
# Errors outside any test. A retry runs only tests, so it cannot show that these went away.
OUTSIDE_TESTS = re.compile(r"Cleanup Failure|OneTimeTearDown|TearDown failed|Catastrophic failure", re.IGNORECASE)


def results(trx):
    """Yields (method's fully qualified name, case name, outcome) for every result in a .trx file."""
    root = ET.parse(trx).getroot()
    names = {}
    for test in root.iterfind(".//t:UnitTest", NS):
        method = test.find("t:TestMethod", NS)
        owner = method.get("className").split(",")[0]
        name = method.get("name").split("(")[0]
        names[test.get("id")] = name if name.startswith(owner + ".") else f"{owner}.{name}"
    for result in root.iterfind(".//t:UnitTestResult", NS):
        yield names[result.get("testId")], result.get("testName"), result.get("outcome")


def main(log, test_filter):
    with open(log, errors="replace") as output:
        text = output.read()
    if ABORTED.search(text):
        sys.exit("Not retrying: the run was aborted, so some tests may not have run.")
    if OUTSIDE_TESTS.search(text):
        sys.exit("Not retrying: the run reported an error outside a test.")

    failed = {}
    for trx in glob.glob("**/TestResults/test-results.trx", recursive=True):
        cases = {(method, case) for method, case, outcome in results(trx) if outcome == "Failed"}
        if cases:
            failed[trx.split("/TestResults/")[0]] = cases
    if not failed:
        sys.exit("Not retrying: the run failed, but no test is reported as failed.")
    # A project that fails with no failed test (or writes no .trx) would be lost behind another project's retry.
    if len(re.findall(r"^Failed!  - ", text, re.MULTILINE)) != len(failed):
        sys.exit("Not retrying: the failed projects do not match the failed tests.")

    still_failing = False
    for project, cases in failed.items():
        # "~" also matches longer names, so the shard's filter still has to apply.
        query = "(" + "|".join(f"FullyQualifiedName~{name}" for name in sorted({method for method, _ in cases})) + f")&{test_filter}"
        code = subprocess.run(
            ["dotnet", "test", project, "--no-build", "-c", "Release", "--filter", query,
             "--blame-hang-timeout", "5m", "--logger", "trx;LogFileName=retry.trx"]).returncode
        try:
            rerun = list(results(f"{project}/TestResults/retry.trx"))
        except FileNotFoundError:
            rerun = []
        # Each failed case must itself pass: another case of the same method proves nothing about it.
        for method, case in sorted(cases):
            label = case if case.startswith(method) else f"{method}: {case}"
            outcomes = {outcome for ran_method, ran_case, outcome in rerun if (ran_method, ran_case) == (method, case)}
            if outcomes == {"Passed"}:
                print(f"::warning title=Flaky test::{label} failed, then passed on retry")
            else:
                print(f"::error title=Failed test::{label} did not pass on retry")
                still_failing = True
        still_failing = still_failing or code != 0
    sys.exit(1 if still_failing else 0)


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
