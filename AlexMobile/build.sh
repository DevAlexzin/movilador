#!/bin/bash
set -eu
cd "$(dirname "$0")"
references=(-r:System.Windows.Forms -r:System.Drawing -r:System.IO.Compression.FileSystem -r:System.IO.Compression -r:System.Web.Extensions)
if [[ -n "${NET48_REFERENCE_ASSEMBLIES:-}" ]]; then
  references=(-noconfig -nostdlib)
  for assembly in mscorlib System System.Core System.Xml System.Windows.Forms System.Drawing System.IO.Compression.FileSystem System.IO.Compression System.Web.Extensions; do
    references+=("-r:$NET48_REFERENCE_ASSEMBLIES/$assembly.dll")
  done
fi
mcs -langversion:7 -target:winexe -platform:anycpu -win32icon:AlexMobile.ico -optimize+ -out:AlexMobile.exe "${references[@]}" Core.cs App.cs Apple.cs Air.cs Wda.cs Cable.cs Direct.cs Viewer.cs -resource:native/AlexUSB.exe,AlexUSB.exe -resource:native/AlexMedia.dll,AlexMedia.dll Controls.cs Touch.cs
makensis -V2 installer.nsi
sha256sum AlexMobile.exe AlexMobile-Setup.exe > SHA256SUMS.txt
