#!/usr/bin/env bash
# Solenna Bay için macOS kurulum paketi (.dmg) üretir.
#
#   ./packaging/macos/build-dmg.sh              → Apple Silicon (M1/M2/M3/M4) için
#   ./packaging/macos/build-dmg.sh osx-x64      → Intel işlemcili Mac için
#
# Gerekenler: .NET SDK (Rider ile gelen yeterli) ve macOS'un kendi araçları
# (sips, iconutil, codesign, hdiutil). Çıktı: dist/SolennaBay-<sürüm>-<mimari>.dmg
#
# Gizli bilgiler (appsettings.json, .env) pakete KONMAZ. Kurulumda veritabanı
# şifresi kurulum.command ile o bilgisayarda yeniden üretilir.
set -euo pipefail

MIMARI="${1:-osx-arm64}"
SURUM="1.0.0"
UYGULAMA_ADI="Solenna Bay"

BURASI="$(cd "$(dirname "$0")" && pwd)"
KOK="$(cd "$BURASI/../.." && pwd)"
PROJE="$KOK/src/SolennaBay/SolennaBay.csproj"
CIKTI="$KOK/dist"
YAYIN="$CIKTI/yayin-$MIMARI"
HAZIRLIK="$CIKTI/dmg-$MIMARI"
APP="$HAZIRLIK/$UYGULAMA_ADI.app"
DMG="$CIKTI/SolennaBay-$SURUM-$MIMARI.dmg"

echo "==> 1/5 Derleniyor ($MIMARI, kendi içinde .NET çalışma ortamıyla)"
rm -rf "$YAYIN" "$HAZIRLIK" "$DMG"
# ML.NET'in derleme betiği Apple Silicon (arm64) hedefini reddeder; uygulamada
# kullanılan SDCA regresyonu yönetilen (managed) kodla çalıştığından bu kontrol kapatılır.
# Rider'dan çalıştırırken de uygulama zaten arm64 olarak çalışmaktadır.
dotnet publish "$PROJE" -c Release -r "$MIMARI" --self-contained true \
    -p:UseAppHost=true -p:DebugType=None \
    -p:EnableMLUnsupportedPlatformTargetCheck=false -o "$YAYIN"
rm -f "$YAYIN/appsettings.json"

echo "==> 2/5 Uygulama paketi (.app) hazırlanıyor"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -R "$YAYIN/." "$APP/Contents/MacOS/"
sed "s/__SURUM__/$SURUM/g" "$BURASI/Info.plist" > "$APP/Contents/Info.plist"

ICONSET="$CIKTI/SolennaBay.iconset"
rm -rf "$ICONSET" && mkdir -p "$ICONSET"
for b in 16 32 128 256 512; do
    sips -z $b $b "$BURASI/ikon.png" --out "$ICONSET/icon_${b}x${b}.png" >/dev/null
    sips -z $((b*2)) $((b*2)) "$BURASI/ikon.png" --out "$ICONSET/icon_${b}x${b}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/SolennaBay.icns"
rm -rf "$ICONSET"

# Güvenlik kontrolü: paketin içinde gizli bilgi kalmamalı
if find "$APP" -name "appsettings.json" -o -name ".env" | grep -q .; then
    echo "HATA: paketin içinde appsettings.json veya .env var, durduruldu." >&2
    exit 1
fi

echo "==> 3/5 İmzalanıyor (yerel, geçici imza)"
codesign --force --deep --sign - "$APP"

echo "==> 4/5 Veritabanı kurulum klasörü ekleniyor"
VT="$HAZIRLIK/Veritabanı Kurulumu"
mkdir -p "$VT"
cp "$KOK/docker-compose.yml" "$VT/"
cp -R "$KOK/database" "$VT/database"
cp "$KOK/.env.example" "$VT/.env.example"
cp "$KOK/src/SolennaBay/appsettings.example.json" "$VT/appsettings.example.json"
cp "$BURASI/kurulum.command" "$VT/kurulum.command"
chmod +x "$VT/kurulum.command"
cp "$BURASI/KURULUM.txt" "$HAZIRLIK/KURULUM.txt"
ln -s /Applications "$HAZIRLIK/Applications"

echo "==> 5/5 Disk görüntüsü (.dmg) oluşturuluyor"
hdiutil create -volname "$UYGULAMA_ADI" -srcfolder "$HAZIRLIK" -ov -format UDZO "$DMG" >/dev/null
rm -rf "$YAYIN" "$HAZIRLIK"

echo
echo "Hazır: $DMG"
