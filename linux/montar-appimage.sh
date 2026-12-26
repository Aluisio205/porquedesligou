#!/bin/bash
# Gera o AppImage em saida/. Precisa de curl, unzip e mksquashfs (pacote squashfs-tools).
set -euo pipefail
cd "$(dirname "$0")"
ELECTRON=45.8.2
CACHE="${CACHE:-$PWD/.cache}"; SAIDA="$PWD/../saida"; T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
mkdir -p "$CACHE" "$SAIDA"
BASE="https://github.com/electron/electron/releases/download/v$ELECTRON"; ZIP="electron-v$ELECTRON-linux-x64.zip"
[ -f "$CACHE/$ZIP" ] || curl -fL "$BASE/$ZIP" -o "$CACHE/$ZIP"
[ -f "$CACHE/SHASUMS256.txt" ] || curl -fL "$BASE/SHASUMS256.txt" -o "$CACHE/SHASUMS256.txt"
(cd "$CACHE" && grep " \*$ZIP\$" SHASUMS256.txt | sha256sum -c -)
# O runtime estático dispensa o pacote libfuse2 no computador de quem usa
[ -f "$CACHE/runtime-x86_64" ] || curl -fL https://github.com/AppImage/type2-runtime/releases/download/continuous/runtime-x86_64 -o "$CACHE/runtime-x86_64"

D="$T/AppDir"; mkdir -p "$D/app"; unzip -q "$CACHE/$ZIP" -d "$D/app"
mv "$D/app/electron" "$D/app/por-que-desligou"
rm -f "$D/app/chrome-sandbox" "$D/app/resources/default_app.asar"
find "$D/app/locales" -name '*.pak' ! -name 'pt-BR.pak' ! -name 'en-US.pak' -delete
A="$D/app/resources/app"; mkdir -p "$A"
cp main.js preload.js coletor.js classificar.js sensores.js historico.js monitor.js carregando.html package.json ../painel/painel.html ../painel/logo.png "$A/"
install -m755 AppRun "$D/AppRun"
cp por-que-desligou.desktop "$D/"; cp ../painel/logo.png "$D/por-que-desligou.png"; ln -s por-que-desligou.png "$D/.DirIcon"
chmod -R u=rwX,go=rX "$D"
mksquashfs "$D" "$T/fs" -root-owned -noappend -comp zstd -Xcompression-level "${NIVEL:-19}" -quiet -no-progress
N="$SAIDA/PorQueDesligou-x86_64.AppImage"
cat "$CACHE/runtime-x86_64" "$T/fs" > "$N"; chmod +x "$N"; ls -lh "$N"
