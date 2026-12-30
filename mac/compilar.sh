#!/bin/bash
# Compila, assina e deixa o app em ~/Applications/Dito.app (sempre no mesmo lugar, para manter as permissões).
set -euo pipefail
cd "$(dirname "$0")"
BASE="$HOME/Library/Application Support/Dito"; APP="$HOME/Applications/Dito.app"; IDENT="local.dito.mac"
[ -x "$BASE/motor/bin/python" ] || { echo "Rode antes: mac/instalar_motor.sh"; exit 1; }
swift build -c release 2>&1
# Certificado próprio, num chaveiro só do Dito: o macOS reconhece o app como o mesmo a cada compilação.
CH="$BASE/assinatura/dito.keychain-db"; SENHA="$BASE/assinatura/senha"
if [ ! -f "$CH" ]; then
  mkdir -p "$BASE/assinatura"; chmod 700 "$BASE/assinatura"
  (umask 077; openssl rand -hex 24 > "$SENHA")
  T=$(mktemp -d); S=$(cat "$SENHA")
  /usr/bin/openssl req -x509 -newkey rsa:2048 -nodes -days 3650 -subj "/CN=Dito Local" -keyout "$T/k.pem" -out "$T/c.pem" \
    -addext "keyUsage=critical,digitalSignature" -addext "extendedKeyUsage=critical,codeSigning" -addext "basicConstraints=critical,CA:false" 2>/dev/null
  /usr/bin/openssl pkcs12 -export -inkey "$T/k.pem" -in "$T/c.pem" -out "$T/c.p12" -passout "pass:$S"
  security create-keychain -p "$S" "$CH"
  security unlock-keychain -p "$S" "$CH"
  security import "$T/c.p12" -k "$CH" -P "$S" -T /usr/bin/codesign >/dev/null
  security set-key-partition-list -S apple-tool:,apple: -s -k "$S" "$CH" >/dev/null
  rm -r "$T"
fi
security unlock-keychain -p "$(cat "$SENHA")" "$CH"
HASH=$(security find-identity -p codesigning "$CH" | awk '/Dito Local/{print $2; exit}')
M=$(mktemp -d); N="$M/Dito.app"; C="$N/Contents"
mkdir -p "$C/MacOS" "$C/Resources/servidor" "$C/Resources/bin"
cp .build/release/Dito "$C/MacOS/Dito"
cp motor_local.py "$C/Resources/"
cp docker_local.sh "$C/Resources/bin/docker"
cp ../servidor/{escriba,transcrever,vozes,eco}.py "$C/Resources/servidor/"
cat > "$C/Info.plist" <<P
<?xml version="1.0" encoding="UTF-8"?><!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleIdentifier</key><string>$IDENT</string><key>CFBundleName</key><string>Makakin</string><key>CFBundleDisplayName</key><string>Makakin</string>
<key>CFBundleExecutable</key><string>Dito</string><key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleIconFile</key><string>Dito</string><key>CFBundleShortVersionString</key><string>1.0</string>
<key>CFBundleDevelopmentRegion</key><string>pt-BR</string><key>LSMinimumSystemVersion</key><string>13.0</string>
<key>NSMicrophoneUsageDescription</key><string>O Makakin grava o seu microfone durante a call para transcrever o que você fala.</string>
<key>NSAudioCaptureUsageDescription</key><string>O Makakin grava o som do computador durante a call para transcrever o que os outros falam.</string>
</dict></plist>
P
"$C/MacOS/Dito" --icone "$M/Dito.iconset" && iconutil -c icns "$M/Dito.iconset" -o "$C/Resources/Dito.icns"
codesign --force --sign "$HASH" --keychain "$CH" --identifier "$IDENT" "$N"
codesign --verify --strict "$N"
if pgrep -f "$APP/Contents/MacOS/Dito" >/dev/null; then echo "O Dito está aberto: feche (Sair) e rode de novo."; rm -r "$M"; exit 1; fi
mkdir -p "$HOME/Applications"; rm -rf "$APP"; mv "$N" "$APP"; rm -r "$M"
echo "ok: $APP"
