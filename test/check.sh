#!/bin/sh
# Checks the built EXE. Run build.sh first. PDF files can be passed as arguments.
set -e; cd "$(dirname "$0")/.."
A=${REFERENCES:-references/v4.8}; Z=out/test; mkdir -p $Z/pdf
echo "== References against .NET Framework 4.8 (must report 0 missing)"
cp "$(find /usr/lib/mono -name Mono.Cecil.dll | head -1)" $Z/
mcs -r:$Z/Mono.Cecil.dll -out:$Z/ApiCheck.exe test/ApiCheck.cs
mono $Z/ApiCheck.exe out/ScanAnhang.exe "$A"
echo "== PDF names"
mcs -langversion:5 -r:System.Drawing -out:$Z/NameTest.exe src/Technik.cs src/PdfAnhang.cs test/NameTest.cs
mono $Z/NameTest.exe
if [ $# -gt 0 ]; then
  echo "== Appending scans to PDFs"
  mcs -langversion:5 -out:$Z/PdfTest.exe src/PdfAnhang.cs test/PdfTest.cs
  mono $Z/PdfTest.exe test/page-color.jpg test/page-gray.jpg $Z/pdf "$@"
fi
