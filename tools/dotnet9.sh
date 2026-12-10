#!/usr/bin/env bash
# Project-local wrapper: use the .NET 9 SDK installed on this NAS.
# dotnet needs ICU on this host; keep the path local to the process.
export LD_LIBRARY_PATH=/opt/data/tools/icu/root/usr/lib/aarch64-linux-gnu${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}
exec /opt/data/tools/dotnet9/dotnet "$@"
