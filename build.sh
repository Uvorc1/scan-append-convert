#!/bin/sh
# Builds ScanAnhang.exe on Linux. Required packages: see README.md, "On Linux".
#
# Important: build against the .NET Framework 4.8 reference assemblies, not against Mono itself.
# Mono has methods that do not exist on Windows (version 1.0 failed because of String.TrimEnd()).
set -e; cd "$(dirname "$0")"
A=${REFERENCES:-references/v4.8}
if [ ! -f "$A/mscorlib.dll" ]; then
  git clone -q --depth 1 --filter=blob:none --sparse https://github.com/mono/reference-assemblies references
  git -C references sparse-checkout set v4.8
fi
(cd src && x86_64-w64-mingw32-windres --preprocessor=gcc --preprocessor-arg=-E --preprocessor-arg=-xc -O res ScanAnhang.rc ScanAnhang.res)
R="-noconfig -nostdlib -langversion:5 -target:winexe -r:$A/mscorlib.dll -r:$A/System.dll -r:$A/System.Core.dll -r:$A/System.Windows.Forms.dll -r:$A/System.Drawing.dll"
mkdir -p out
mcs $R -optimize+ -win32res:src/ScanAnhang.res -out:out/ScanAnhang.exe src/*.cs
mcs $R -debug -define:SIMULATION -out:out/Simulation.exe src/*.cs test/Simulation.cs
echo "Done: out/ScanAnhang.exe and out/Simulation.exe"
