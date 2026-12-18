#!/bin/bash
set -eu
cd "$(dirname "$0")"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
mcs -langversion:7 -main:AlexMobile.Tests -out:"$tmp/Tests.exe" -r:System.Windows.Forms -r:System.Drawing -r:System.IO.Compression.FileSystem -r:System.IO.Compression -r:System.Web.Extensions Core.cs App.cs Apple.cs Air.cs Wda.cs Cable.cs Direct.cs Viewer.cs -resource:native/AlexUSB.exe,AlexUSB.exe -resource:native/AlexMedia.dll,AlexMedia.dll Controls.cs Touch.cs Tests.cs
HOME="$tmp" XDG_DATA_HOME="$tmp/data" mono "$tmp/Tests.exe" "$@"
