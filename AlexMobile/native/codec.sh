#!/bin/bash
set -eu
src="$(cd "$(dirname "$0")" && pwd)"
./configure --target-os=mingw32 --arch=x86_64 --enable-cross-compile --cross-prefix=x86_64-w64-mingw32- \
 --disable-autodetect --disable-everything --disable-programs --disable-doc --disable-avdevice --disable-avfilter \
 --disable-avformat --disable-swresample --disable-network --disable-debug --enable-decoder=hevc,aac \
 --enable-d3d11va --enable-hwaccel=hevc_d3d11va,hevc_d3d11va2 --enable-swscale
grep -q '^#define CONFIG_HEVC_D3D11VA2_HWACCEL 1$' config_components.h
make -j4
x86_64-w64-mingw32-gcc -shared -O3 -static -s -I. "$src/codec.c" -o AlexMedia.dll \
 -Wl,--start-group libavcodec/libavcodec.a libswscale/libswscale.a libavutil/libavutil.a -Wl,--end-group -lwinmm -lbcrypt -luser32 -lole32 -lm
mv AlexMedia.dll "$src/AlexMedia.dll"
