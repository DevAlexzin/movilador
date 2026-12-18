#!/bin/bash
set -eu
cd "$(dirname "$0")"
mcs -langversion:7 -target:winexe -platform:anycpu -win32icon:AlexMobile.ico -optimize+ -out:AlexMobile.exe -r:System.Windows.Forms -r:System.Drawing -r:System.IO.Compression.FileSystem -r:System.IO.Compression -r:System.Web.Extensions Core.cs App.cs Apple.cs Air.cs Wda.cs Cable.cs Direct.cs Viewer.cs -resource:native/AlexUSB.exe,AlexUSB.exe -resource:native/AlexMedia.dll,AlexMedia.dll Controls.cs Touch.cs
makensis -V2 installer.nsi
sha256sum AlexMobile.exe AlexMobile-Setup.exe > SHA256SUMS.txt
