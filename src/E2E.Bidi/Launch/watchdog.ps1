# Copyright 2026 TesterArmy.
# Modified by Dario Kondratiuk.
# SPDX-License-Identifier: Apache-2.0
#
# Ends a browser its worker can no longer end: the Windows form of watchdog.sh (upstream's packages/bidi/src/launch/watchdog.ts). When the
# worker's pipe on stdin closes without a word, it kills the browser's process tree and removes the profile. .NET-only.
# Unlike watchdog.sh it reads no start time, so it cannot tell a browser whose id another process took over; it kills unless the worker said `exited`.
# Usage: powershell -File watchdog.ps1 <pid> <profile>
param([string]$BrowserPid, [string]$Profile)

$id = 0
if (-not [int]::TryParse($BrowserPid, [ref]$id) -or $id -le 0 -or [string]::IsNullOrEmpty($Profile)) { exit 2 }
$released = $false
$exited = $false
while ($null -ne ($line = [Console]::In.ReadLine())) {
  if ($line -eq 'released') { $released = $true }
  if ($line -eq 'exited') { $exited = $true }
}
if (-not $released) {
  if (-not $exited) {
    & taskkill /PID $id /T /F *> $null
  }
  for ($attempt = 0; $attempt -lt 10; $attempt++) {
    Remove-Item -LiteralPath $Profile -Recurse -Force -ErrorAction SilentlyContinue
    if (-not (Test-Path -LiteralPath $Profile)) { break }
    Start-Sleep -Milliseconds 200
  }
}
exit 0
