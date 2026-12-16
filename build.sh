#!/usr/bin/env bash
# Builds dist/Clipr-Setup.exe: the app + ffmpeg packed inside one installer.
# Needs: .NET 8 SDK (with WindowsDesktop), python3 + brotli, and ffmpeg.exe (Windows, BtbN build) in $FFMPEG_EXE.
set -euo pipefail
cd "$(dirname "$0")"
FFMPEG_EXE=${FFMPEG_EXE:-payload/ffmpeg.exe}
rm -rf out/app out/setup && mkdir -p out/app out/payload dist
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o out/app
python3 - "$FFMPEG_EXE" <<'PY'
import brotli, sys, os
def pack(src, dst, q):
    if os.path.exists(dst) and os.path.getmtime(dst) > os.path.getmtime(src): return
    open(dst, 'wb').write(brotli.compress(open(src, 'rb').read(), quality=q, lgwin=24))
pack('out/app/Clipr.exe', 'out/payload/Clipr.exe.br', 9)
pack(sys.argv[1], 'out/payload/ffmpeg.exe.br', 11)
PY
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none \
  -p:SetupBuild=true -p:PayloadDir="$PWD/out/payload" -o out/setup
cp out/setup/Clipr.exe dist/Clipr-Setup.exe
ls -la dist
