# Copyright 2026 TesterArmy.
# Modified by Dario Kondratiuk.
# SPDX-License-Identifier: Apache-2.0
#
# Ends a browser its worker can no longer end. Port of upstream's packages/bidi/src/launch/watchdog.ts (its `watch`; `startWatchdog` is
# Watchdog.cs). The browser leads a process group of its own and is driven over a debugging port, so nothing ties its life to the worker's.
# This process holds a pipe from the worker on its stdin instead. When the pipe closes without a word, the worker is gone: it kills the
# browser's process group and removes the profile. .NET-only: a POSIX shell script, so a host needs no Node to have a watchdog.
# Usage: sh watchdog.sh <pid> <profile>

pid=$1
profile=$2
case $pid in
  '' | *[!0-9]* | 0) exit 2 ;;
esac
[ -n "$profile" ] || exit 2

# When the process $1 started, or nothing when no such process runs or its start cannot be read. Two reads that agree name the same
# process: a process id another process took over has another start time.
started_at() {
  if [ -r "/proc/$1/stat" ]; then
    # The fields after the command's closing parenthesis; the start time is the stat file's 22nd field.
    stat=$(cat "/proc/$1/stat" 2>/dev/null) || return 0
    rest=${stat##*) }
    printf '%s\n' "$rest" | cut -d' ' -f20
  elif [ ! -d /proc/self ]; then
    ps -o lstart= -p "$1" 2>/dev/null | sed 's/^ *//;s/ *$//'
  fi
}

# Read first, while the browser that was just spawned is surely the process at $pid.
browser_started=$(started_at "$pid")
released=0
exited=0
# Said by the worker once it closed the browser and removed the profile ("released"), or when the browser exited on its own ("exited"):
# its process id may name another process later, so only the profile is left to remove.
while IFS= read -r line || [ -n "$line" ]; do
  [ "$line" = released ] && released=1
  [ "$line" = exited ] && exited=1
done

if [ "$released" = 0 ]; then
  # The group is killed unless another process, one with another start time, took the browser's id: then its group may be that
  # process's. A start time that cannot be read is no evidence of a takeover.
  now=$(started_at "$pid")
  taken_over=0
  if [ -n "$browser_started" ] && [ -n "$now" ] && [ "$now" != "$browser_started" ]; then
    taken_over=1
  fi
  if [ "$exited" = 0 ] && [ "$taken_over" = 0 ]; then
    # The group is the browser's while any process in it lives, so the group's leader is never killed alone.
    kill -s KILL -- "-$pid" 2>/dev/null
  fi
  # The browser's helpers can hold files for a moment after the kill.
  attempt=0
  while [ "$attempt" -lt 10 ]; do
    rm -rf -- "$profile" 2>/dev/null
    [ -e "$profile" ] || break
    attempt=$((attempt + 1))
    sleep 0.2 2>/dev/null || sleep 1
  done
fi
exit 0
