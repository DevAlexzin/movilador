#!/bin/bash
set -eu
cd "$(dirname "$0")"
base=$PWD
dir=$(mktemp -d)
trap 'rm -rf "$dir"' EXIT
sha256sum -c source/SHA256SUMS
cd "$dir"
tar xzf "$base/source/iphone-link-5.1.0-crates.tar.gz"
cat >Cargo.toml <<'TOML'
[workspace]
resolver = "2"
members = ["crates/iphone-link-apple", "crates/iphone-link-audio","crates/iphone-link-video"]
[profile.release]
opt-level = 3
lto = "thin"
codegen-units = 1
strip = true
[profile.release.package."*"]
opt-level = "s"
TOML
python3 "$base/bridge.py"
cargo build --offline -p iphone-link-apple --release --target x86_64-pc-windows-gnu --bin AlexUSB
cp target/x86_64-pc-windows-gnu/release/AlexUSB.exe "$base/"
if [ "${1:-}" != "--usb-only" ]; then
 tar xzf "$base/source/FFmpeg-n8.1.2.tar.gz"
 cd FFmpeg-n8.1.2
 bash "$base/codec.sh"
fi
