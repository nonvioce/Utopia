#!/usr/bin/env python3
"""Run the NAS .NET 9 SDK with ICU on LD_LIBRARY_PATH.

Usage: python3 -I tools/dotnet9.py <dotnet args...>
"""
import os
import sys

DOTNET = "/opt/data/tools/dotnet9/dotnet"
ICU = "/opt/data/tools/icu/root/usr/lib/aarch64-linux-gnu"

env = dict(os.environ)
env["LD_LIBRARY_PATH"] = ICU + (":" + env["LD_LIBRARY_PATH"] if env.get("LD_LIBRARY_PATH") else "")
os.execve(DOTNET, [DOTNET] + sys.argv[1:], env)
