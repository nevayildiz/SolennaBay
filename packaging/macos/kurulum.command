#!/bin/bash
# Solenna Bay veritabanı kurulumu. Çift tıklayınca Terminal'de çalışır.
#  1) Docker Desktop'ın açık olduğunu kontrol eder
#  2) Bu bilgisayara özel rastgele bir veritabanı şifresi üretir (.env)
#  3) PostgreSQL'i Docker'da başlatır; ilk açılışta örnek veriler yüklenir
#  4) Uygulamanın ayar dosyasını ~/Library/Application Support/SolennaBay içine yazar
cd "$(dirname "$0")" || exit 1

bitir() { echo; read -r -p "Kapatmak için Enter'a basın..." _; exit "${1:-0}"; }

echo "Solenna Bay veritabanı kurulumu"
echo "-------------------------------"

if ! command -v docker >/dev/null 2>&1; then
    echo "Docker bulunamadı. Önce Docker Desktop'ı kurun: https://www.docker.com/products/docker-desktop/"
    bitir 1
fi
if ! docker info >/dev/null 2>&1; then
    echo "Docker Desktop açık değil. Docker Desktop'ı açın, simgesi hazır olunca bu dosyayı tekrar çalıştırın."
    bitir 1
fi

if [ -f .env ]; then
    SIFRE="$(grep '^DB_SIFRE=' .env | cut -d= -f2-)"
    echo "Mevcut .env dosyası kullanılıyor."
else
    SIFRE="$(LC_ALL=C tr -dc 'A-Za-z0-9' </dev/urandom | head -c 24)"
    printf 'DB_KULLANICI=solenna\nDB_SIFRE=%s\n' "$SIFRE" > .env
    chmod 600 .env
    echo "Veritabanı şifresi üretildi (.env dosyasında)."
fi

echo "PostgreSQL başlatılıyor..."
if ! docker compose up -d; then
    echo "Docker konteyneri başlatılamadı. 5433 portu ya da 'solennabay-db' adı başka bir konteynerde kullanılıyor olabilir."
    bitir 1
fi

echo -n "Örnek veriler yükleniyor (ilk kurulumda yaklaşık 30 saniye)"
for _ in $(seq 1 90); do
    if docker exec solennabay-db pg_isready -h 127.0.0.1 -U solenna -d solennabay >/dev/null 2>&1; then
        HAZIR=1; break
    fi
    echo -n "."; sleep 2
done
echo
if [ -z "${HAZIR:-}" ]; then
    echo "Veritabanı 3 dakikada hazır olmadı. 'docker logs solennabay-db' ile kayıtlara bakın."
    bitir 1
fi
echo "Veritabanı hazır."

KLASOR="$HOME/Library/Application Support/SolennaBay"
AYAR="$KLASOR/appsettings.json"
mkdir -p "$KLASOR"
if [ -f "$AYAR" ]; then
    echo "Ayar dosyası zaten var, değiştirilmedi: $AYAR"
else
    echo
    echo "Sole yapay zeka asistanı için Google AI Studio'dan alınan ücretsiz Gemini API anahtarı gerekir."
    read -r -p "Anahtarı yapıştırın (yoksa Enter'a basın, sonra da eklenebilir): " ANAHTAR
    ANAHTAR="$(printf '%s' "$ANAHTAR" | tr -cd 'A-Za-z0-9_-')"
    [ -z "$ANAHTAR" ] && ANAHTAR="GOOGLE_AI_STUDIO_API_ANAHTARI"
    sed -e "s|\.env_DOSYASINDAKI_SIFRE|$SIFRE|" -e "s|GOOGLE_AI_STUDIO_API_ANAHTARI|$ANAHTAR|" \
        appsettings.example.json > "$AYAR"
    chmod 600 "$AYAR"
    echo "Ayar dosyası yazıldı: $AYAR"
fi

echo
echo "Kurulum tamam. Uygulamalar klasöründen Solenna Bay'i açabilirsiniz."
echo "Demo hesaplar giriş ekranında yazılıdır (şifre: 123456)."
bitir 0
