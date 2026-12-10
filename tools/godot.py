#!/usr/bin/env python3
"""Run the NAS Godot mono build with the .NET 9 runtime root and ICU.

Usage: python3 -I tools/godot.py <godot args...>
"""
import os
import sys

GODOT = "/opt/data/tools/godot/Godot_v4.7.2-stable_mono_linux_arm64/Godot_v4.7.2-stable_mono_linux.arm64"
DOTNET_ROOT = "/opt/data/tools/dotnet9"
ICU = "/opt/data/tools/icu/root/usr/lib/aarch64-linux-gnu"

env = dict(os.environ)
env["DOTNET_ROOT"] = DOTNET_ROOT
env["PATH"] = DOTNET_ROOT + (":" + env["PATH"] if env.get("PATH") else "")
env["LD_LIBRARY_PATH"] = ICU + (":" + env["LD_LIBRARY_PATH"] if env.get("LD_LIBRARY_PATH") else "")
os.execve(GODOT, [GODOT] + sys.argv[1:], env)
