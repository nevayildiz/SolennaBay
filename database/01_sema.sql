-- =====================================================================
--  Solenna Bay Hotel & Spa — Veritabanı Şeması
--  PostgreSQL 14+
--  Çalıştırma: önce "solennabay" adında boş bir veritabanı oluşturun,
--  sonra bu dosyayı, ardından 02_ornek_veri.sql ve 03_personel_ve_gecmis.sql dosyalarını çalıştırın.
-- =====================================================================

-- Çakışan rezervasyon engeli için (EXCLUDE USING gist) gerekli
CREATE EXTENSION IF NOT EXISTS btree_gist;
-- Örnek verideki şifre hash'leri (bcrypt) için gerekli
CREATE EXTENSION IF NOT EXISTS pgcrypto;

-- Dosya tekrar çalıştırılabilsin diye önce eski tabloları sil
DROP TABLE IF EXISTS islem_gecmisi, faturalar, odemeler, rezervasyon_ekstralari, ekstra_hizmetler,
    rezervasyonlar, sezon_fiyatlari, odalar, oda_tipleri, misafirler, personel, kullanicilar CASCADE;
DROP SEQUENCE IF EXISTS rezervasyon_no_seq, fatura_no_seq;

-- ---------------------------------------------------------------------
-- 1. KULLANICILAR — sisteme giriş yapan herkes (misafir + personel)
-- ---------------------------------------------------------------------
CREATE TABLE kullanicilar (
    id                SERIAL PRIMARY KEY,
    eposta            VARCHAR(120) NOT NULL UNIQUE,
    sifre_hash        VARCHAR(100) NOT NULL,
    rol               VARCHAR(20)  NOT NULL CHECK (rol IN ('Misafir', 'Resepsiyon', 'Yonetici', 'KatHizmetleri', 'Muhasebe')),
    aktif_mi          BOOLEAN      NOT NULL DEFAULT TRUE,
    olusturma_tarihi  TIMESTAMPTZ  NOT NULL DEFAULT now()
);

-- ---------------------------------------------------------------------
-- 2. PERSONEL
-- ---------------------------------------------------------------------
CREATE TABLE personel (
    id                  SERIAL PRIMARY KEY,
    kullanici_id        INT NOT NULL UNIQUE REFERENCES kullanicilar(id) ON DELETE CASCADE,
    ad                  VARCHAR(50) NOT NULL,
    soyad               VARCHAR(50) NOT NULL,
    telefon             VARCHAR(20),
    eposta              VARCHAR(120),
    gorev               VARCHAR(50) NOT NULL,
    ise_baslama_tarihi  DATE NOT NULL DEFAULT CURRENT_DATE
);

-- ---------------------------------------------------------------------
-- 3. MİSAFİRLER — hesabı olmadan resepsiyondan gelenler de kaydedilir
-- ---------------------------------------------------------------------
CREATE TABLE misafirler (
    id             SERIAL PRIMARY KEY,
    kullanici_id   INT UNIQUE REFERENCES kullanicilar(id) ON DELETE SET NULL,
    ad             VARCHAR(50) NOT NULL,
    soyad          VARCHAR(50) NOT NULL,
    tc_kimlik_no   CHAR(11) UNIQUE CHECK (tc_kimlik_no ~ '^[1-9][0-9]{10}$'),
    pasaport_no    VARCHAR(20),
    uyruk          VARCHAR(50) NOT NULL DEFAULT 'Türkiye',
    telefon        VARCHAR(20),
    eposta         VARCHAR(120),
    dogum_tarihi   DATE,
    vip_mi         BOOLEAN NOT NULL DEFAULT FALSE,
    notlar         TEXT,
    -- Türk vatandaşı ise TC, değilse pasaport numarası zorunlu
    CONSTRAINT kimlik_zorunlu CHECK (tc_kimlik_no IS NOT NULL OR pasaport_no IS NOT NULL)
);

-- ---------------------------------------------------------------------
-- 4. ODA TİPLERİ — kategori sütunu C# tarafında kalıtım (TPH) için kullanılır
-- ---------------------------------------------------------------------
CREATE TABLE oda_tipleri (
    id           SERIAL PRIMARY KEY,
    ad           VARCHAR(60)   NOT NULL UNIQUE,
    kategori     VARCHAR(20)   NOT NULL CHECK (kategori IN ('Standart', 'Deluxe', 'Suit', 'Aile')),
    kapasite     SMALLINT      NOT NULL CHECK (kapasite BETWEEN 1 AND 8),
    metrekare    SMALLINT      NOT NULL CHECK (metrekare > 0),
    taban_fiyat  NUMERIC(10,2) NOT NULL CHECK (taban_fiyat > 0),
    aciklama     TEXT,
    ozellikler   TEXT[]        NOT NULL DEFAULT '{}'
);

-- ---------------------------------------------------------------------
-- 5. ODALAR
-- ---------------------------------------------------------------------
CREATE TABLE odalar (
    id           SERIAL PRIMARY KEY,
    oda_no       VARCHAR(10) NOT NULL UNIQUE,
    kat          SMALLINT    NOT NULL CHECK (kat BETWEEN 0 AND 20),
    oda_tipi_id  INT         NOT NULL REFERENCES oda_tipleri(id),
    manzara      VARCHAR(10) NOT NULL CHECK (manzara IN ('Deniz', 'Bahce')),
    durum        VARCHAR(15) NOT NULL DEFAULT 'Bos' CHECK (durum IN ('Bos', 'Dolu', 'Temizlikte', 'Arizali'))
);

-- ---------------------------------------------------------------------
-- 6. SEZON FİYATLARI — taban fiyat bu çarpanla çarpılır
-- ---------------------------------------------------------------------
CREATE TABLE sezon_fiyatlari (
    id           SERIAL PRIMARY KEY,
    oda_tipi_id  INT          REFERENCES oda_tipleri(id) ON DELETE CASCADE, -- NULL = tüm oda tipleri
    ad           VARCHAR(50)  NOT NULL,
    baslangic    DATE         NOT NULL,
    bitis        DATE         NOT NULL,
    carpan       NUMERIC(4,2) NOT NULL CHECK (carpan > 0),
    CHECK (bitis >= baslangic)
);

-- ---------------------------------------------------------------------
-- 7. REZERVASYONLAR — sistemin kalbi
-- ---------------------------------------------------------------------
CREATE SEQUENCE rezervasyon_no_seq START 1000;

CREATE TABLE rezervasyonlar (
    id                      SERIAL PRIMARY KEY,
    rezervasyon_no          VARCHAR(20) NOT NULL UNIQUE
                            DEFAULT ('SB-' || to_char(now(), 'YYYY') || '-' || lpad(nextval('rezervasyon_no_seq')::text, 5, '0')),
    misafir_id              INT  NOT NULL REFERENCES misafirler(id),
    oda_id                  INT  NOT NULL REFERENCES odalar(id),
    giris_tarihi            DATE NOT NULL,
    cikis_tarihi            DATE NOT NULL,
    yetiskin                SMALLINT NOT NULL DEFAULT 1 CHECK (yetiskin >= 1),
    cocuk                   SMALLINT NOT NULL DEFAULT 0 CHECK (cocuk >= 0),
    durum                   VARCHAR(15) NOT NULL DEFAULT 'Onayli'
                            CHECK (durum IN ('Opsiyonlu', 'Onayli', 'Konakliyor', 'Tamamlandi', 'Iptal')),
    kanal                   VARCHAR(15) NOT NULL DEFAULT 'Resepsiyon' CHECK (kanal IN ('Resepsiyon', 'Online')),
    gecelik_fiyat           NUMERIC(10,2) NOT NULL CHECK (gecelik_fiyat >= 0),  -- rezervasyon anında sabitlenir
    toplam_tutar            NUMERIC(12,2) NOT NULL CHECK (toplam_tutar >= 0),
    olusturan_kullanici_id  INT REFERENCES kullanicilar(id),
    olusturma_tarihi        TIMESTAMPTZ NOT NULL DEFAULT now(),
    notlar                  TEXT,
    CHECK (cikis_tarihi > giris_tarihi),
    -- AYNI ODAYA ÇAKIŞAN TARİHLERLE İKİ REZERVASYON GİRİLEMEZ (iptaller hariç).
    -- [giriş, çıkış) aralığı: çıkış günü başka misafir aynı gün giriş yapabilir.
    CONSTRAINT rezervasyon_cakismasi EXCLUDE USING gist (
        oda_id WITH =,
        daterange(giris_tarihi, cikis_tarihi, '[)') WITH &&
    ) WHERE (durum <> 'Iptal')
);

CREATE INDEX ix_rezervasyon_tarih  ON rezervasyonlar (giris_tarihi, cikis_tarihi);
CREATE INDEX ix_rezervasyon_misafir ON rezervasyonlar (misafir_id);

-- ---------------------------------------------------------------------
-- 8. EKSTRA HİZMETLER — katalog
-- ---------------------------------------------------------------------
CREATE TABLE ekstra_hizmetler (
    id        SERIAL PRIMARY KEY,
    ad        VARCHAR(80)   NOT NULL UNIQUE,
    kategori  VARCHAR(20)   NOT NULL CHECK (kategori IN ('Transfer', 'Spa', 'Restoran', 'Minibar', 'GecCikis', 'Diger')),
    fiyat     NUMERIC(10,2) NOT NULL CHECK (fiyat >= 0),
    aktif_mi  BOOLEAN       NOT NULL DEFAULT TRUE
);

-- ---------------------------------------------------------------------
-- 9. REZERVASYON EKSTRALARI — konaklamaya eklenen hizmetler
-- ---------------------------------------------------------------------
CREATE TABLE rezervasyon_ekstralari (
    id                SERIAL PRIMARY KEY,
    rezervasyon_id    INT NOT NULL REFERENCES rezervasyonlar(id) ON DELETE CASCADE,
    ekstra_hizmet_id  INT NOT NULL REFERENCES ekstra_hizmetler(id),
    adet              SMALLINT      NOT NULL DEFAULT 1 CHECK (adet > 0),
    birim_fiyat       NUMERIC(10,2) NOT NULL CHECK (birim_fiyat >= 0),  -- eklendiği andaki fiyat
    tarih             TIMESTAMPTZ   NOT NULL DEFAULT now()
);

-- ---------------------------------------------------------------------
-- 10. ÖDEMELER
-- ---------------------------------------------------------------------
CREATE TABLE odemeler (
    id              SERIAL PRIMARY KEY,
    rezervasyon_id  INT NOT NULL REFERENCES rezervasyonlar(id) ON DELETE CASCADE,
    tutar           NUMERIC(12,2) NOT NULL CHECK (tutar > 0),
    yontem          VARCHAR(10)   NOT NULL CHECK (yontem IN ('Nakit', 'Kart', 'Havale', 'Online')),
    tarih           TIMESTAMPTZ   NOT NULL DEFAULT now()
);

-- ---------------------------------------------------------------------
-- 11. FATURALAR — konaklama için KDV %10
-- ---------------------------------------------------------------------
CREATE SEQUENCE fatura_no_seq START 1;

CREATE TABLE faturalar (
    id              SERIAL PRIMARY KEY,
    rezervasyon_id  INT NOT NULL UNIQUE REFERENCES rezervasyonlar(id) ON DELETE CASCADE,
    fatura_no       VARCHAR(20) NOT NULL UNIQUE
                    DEFAULT ('FT-' || to_char(now(), 'YYYY') || '-' || lpad(nextval('fatura_no_seq')::text, 6, '0')),
    ara_toplam      NUMERIC(12,2) NOT NULL,
    kdv_orani       NUMERIC(4,2)  NOT NULL DEFAULT 0.10,
    kdv             NUMERIC(12,2) NOT NULL,
    toplam          NUMERIC(12,2) NOT NULL,
    kesim_tarihi    TIMESTAMPTZ   NOT NULL DEFAULT now()
);
