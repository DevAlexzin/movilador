#!/bin/bash
set -eu
cd "$(dirname "$0")"
mcs -langversion:7 -target:winexe -platform:anycpu -win32icon:AlexMobile.ico -optimize+ -out:AlexMobile.exe -r:System.Windows.Forms -r:System.Drawing -r:System.IO.Compression.FileSystem -r:System.IO.Compression Core.cs App.cs Apple.cs
makensis -V2 installer.nsi
sha256sum AlexMobile.exe AlexMobile-Setup.exe > SHA256SUMS.txt
