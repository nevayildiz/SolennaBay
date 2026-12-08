-- =====================================================================
--  Solenna Bay Hotel & Spa — Adım 5: personel rolleri ve işlem geçmişi
--  01_sema.sql ve 02_ornek_veri.sql'den SONRA çalıştırılır.
--  Mevcut verilere dokunmaz (rezervasyonlarınız, misafirleriniz kalır);
--  tekrar çalıştırılabilir, ancak işlem geçmişi her seferinde baştan üretilir.
--
--  Eklenenler:
 --    • Yeni personel hesapları (şifre hepsinde 123456):
--        emre.aydin@solennabay.com     → Gece Resepsiyon Şefi (Resepsiyon)
--        zeynep.ozturk@solennabay.com  → Resepsiyon Görevlisi (Resepsiyon)
--        ayten.koc@solennabay.com      → Kat Hizmetleri Şefi (KatHizmetleri)
--        mert.celik@solennabay.com     → Oda Görevlisi (KatHizmetleri)
--        burcu.sahin@solennabay.com    → Muhasebe Uzmanı (Muhasebe)
--        okan.yalcin@solennabay.com    → işten ayrılmış, hesabı PASİF (giriş yapamaz)
--    • islem_gecmisi tablosu: kim, ne zaman, hangi işlemi yaptı (son 90 gün örnek kayıtlarla)
-- =====================================================================

SELECT setseed(0.17);

-- ---------------------------------------------------------------------
-- 1. Yeni roller
-- ---------------------------------------------------------------------
ALTER TABLE kullanicilar DROP CONSTRAINT IF EXISTS kullanicilar_rol_check;
ALTER TABLE kullanicilar ADD CONSTRAINT kullanicilar_rol_check
    CHECK (rol IN ('Misafir', 'Resepsiyon', 'Yonetici', 'KatHizmetleri', 'Muhasebe'));

-- ---------------------------------------------------------------------
-- 2. İşlem geçmişi (denetim kaydı)
-- ---------------------------------------------------------------------
DROP TABLE IF EXISTS islem_gecmisi;

CREATE TABLE islem_gecmisi (
    id              BIGSERIAL PRIMARY KEY,
    zaman           TIMESTAMPTZ NOT NULL DEFAULT now(),
    kullanici_id    INT REFERENCES kullanicilar(id) ON DELETE SET NULL,   -- NULL = sistem / online misafir
    islem           VARCHAR(20) NOT NULL CHECK (islem IN ('Rezervasyon', 'CheckIn', 'CheckOut', 'Iptal', 'Odeme',
                                                          'Ekstra', 'OdaDurumu', 'Misafir', 'Personel', 'Fiyat')),
    rezervasyon_id  INT REFERENCES rezervasyonlar(id) ON DELETE CASCADE,
    aciklama        TEXT NOT NULL
);

CREATE INDEX ix_islem_zaman       ON islem_gecmisi (zaman DESC);
CREATE INDEX ix_islem_rezervasyon ON islem_gecmisi (rezervasyon_id);
CREATE INDEX ix_islem_kullanici   ON islem_gecmisi (kullanici_id, zaman DESC);

-- ---------------------------------------------------------------------
-- 3. Yeni personel
-- ---------------------------------------------------------------------
INSERT INTO kullanicilar (eposta, sifre_hash, rol, aktif_mi) VALUES
 ('emre.aydin@solennabay.com',    crypt('123456', gen_salt('bf', 10)), 'Resepsiyon',    TRUE),
 ('zeynep.ozturk@solennabay.com', crypt('123456', gen_salt('bf', 10)), 'Resepsiyon',    TRUE),
 ('ayten.koc@solennabay.com',     crypt('123456', gen_salt('bf', 10)), 'KatHizmetleri', TRUE),
 ('mert.celik@solennabay.com',    crypt('123456', gen_salt('bf', 10)), 'KatHizmetleri', TRUE),
 ('burcu.sahin@solennabay.com',   crypt('123456', gen_salt('bf', 10)), 'Muhasebe',      TRUE),
 ('okan.yalcin@solennabay.com',   crypt('123456', gen_salt('bf', 10)), 'Resepsiyon',    FALSE)
ON CONFLICT (eposta) DO NOTHING;

INSERT INTO personel (kullanici_id, ad, soyad, telefon, eposta, gorev, ise_baslama_tarihi)
SELECT k.id, v.ad, v.soyad, v.telefon, v.eposta, v.gorev, v.baslama::date
FROM (VALUES
 ('emre.aydin@solennabay.com',    'Emre',   'Aydın',  '0532 377 81 04', 'Gece Resepsiyon Şefi', '2022-02-01'),
 ('zeynep.ozturk@solennabay.com', 'Zeynep', 'Öztürk', '0536 145 92 37', 'Resepsiyon Görevlisi', '2025-06-10'),
 ('ayten.koc@solennabay.com',     'Ayten',  'Koç',    '0542 610 33 58', 'Kat Hizmetleri Şefi',  '2020-04-01'),
 ('mert.celik@solennabay.com',    'Mert',   'Çelik',  '0544 289 70 16', 'Oda Görevlisi',        '2024-05-20'),
 ('burcu.sahin@solennabay.com',   'Burcu',  'Şahin',  '0530 952 46 81', 'Muhasebe Uzmanı',      '2022-09-12'),
 ('okan.yalcin@solennabay.com',   'Okan',   'Yalçın', '0538 704 15 62', 'Resepsiyon Görevlisi', '2021-06-01')
) AS v(eposta, ad, soyad, telefon, gorev, baslama)
JOIN kullanicilar k ON k.eposta = v.eposta
WHERE NOT EXISTS (SELECT 1 FROM personel p WHERE p.kullanici_id = k.id);

-- ---------------------------------------------------------------------
-- 4. Örnek veride düzeltme: rezervasyonların oluşturulma anı
--    (gelecekteki konaklamaların bir kısmı "gelecekte oluşturulmuş" görünüyordu;
--     ayrıca hepsi gece yarısındaydı — mesai saatlerine dağıtılır)
-- ---------------------------------------------------------------------
UPDATE rezervasyonlar
SET olusturma_tarihi = olusturma_tarihi + (8 + random() * 13) * interval '1 hour'
WHERE olusturma_tarihi = date_trunc('day', olusturma_tarihi);

UPDATE rezervasyonlar
SET olusturma_tarihi = now() - (1 + random() * 20) * interval '1 day'
WHERE olusturma_tarihi > now();

-- ---------------------------------------------------------------------
-- 5. İşlem geçmişi örnek kayıtları (son 90 gün)
-- ---------------------------------------------------------------------
CREATE OR REPLACE FUNCTION sb_tl(n NUMERIC) RETURNS TEXT
    LANGUAGE sql IMMUTABLE AS $f$ SELECT '₺' || replace(to_char(round(n), 'FM999,999,990'), ',', '.') $f$;

DO $$
DECLARE
    onburo  INT[];   -- aktif ön büro: Neva, Can, Emre, Zeynep
    eski    INT;     -- Okan: 45 gün önce ayrıldı
    katci   INT[];   -- kat hizmetleri: Ayten, Mert
    mudur   INT;
    ayrilis TIMESTAMPTZ := now() - interval '45 days';
BEGIN
    SELECT array_agg(id ORDER BY id) INTO onburo FROM kullanicilar
    WHERE eposta IN ('neva.yildiz@solennabay.com', 'can.demir@solennabay.com',
                     'emre.aydin@solennabay.com', 'zeynep.ozturk@solennabay.com');
    SELECT id INTO eski  FROM kullanicilar WHERE eposta = 'okan.yalcin@solennabay.com';
    SELECT array_agg(id ORDER BY id) INTO katci FROM kullanicilar
    WHERE eposta IN ('ayten.koc@solennabay.com', 'mert.celik@solennabay.com');
    SELECT id INTO mudur FROM kullanicilar WHERE eposta = 'yonetici@solennabay.com';

    -- Rezervasyonu oluşturan personel: resepsiyon kanalı → ön büro, online → misafirin kendisi (personel yok)
    UPDATE rezervasyonlar SET olusturan_kullanici_id = NULL WHERE kanal = 'Online';
    UPDATE rezervasyonlar
    SET olusturan_kullanici_id = CASE
            WHEN olusturma_tarihi < ayrilis AND random() < 0.2 THEN eski
            ELSE onburo[1 + floor(random() * array_length(onburo, 1))::int] END
    WHERE kanal = 'Resepsiyon';

    -- Rezervasyon oluşturma
    INSERT INTO islem_gecmisi (zaman, kullanici_id, islem, rezervasyon_id, aciklama)
    SELECT r.olusturma_tarihi,
           CASE WHEN r.kanal = 'Online' THEN m.kullanici_id ELSE r.olusturan_kullanici_id END,
           'Rezervasyon', r.id,
           CASE WHEN r.kanal = 'Online' THEN 'Online rezervasyon' ELSE 'Rezervasyon oluşturuldu' END
             || format(' · %s · Oda %s · %s gece · %s', r.rezervasyon_no, o.oda_no,
                       r.cikis_tarihi - r.giris_tarihi, sb_tl(r.toplam_tutar))
    FROM rezervasyonlar r
    JOIN odalar o ON o.id = r.oda_id
    JOIN misafirler m ON m.id = r.misafir_id
    WHERE r.olusturma_tarihi >= now() - interval '90 days';

    -- Giriş (check-in)
    INSERT INTO islem_gecmisi (zaman, kullanici_id, islem, rezervasyon_id, aciklama)
    SELECT t.zaman,
           CASE WHEN t.zaman < ayrilis AND random() < 0.2 THEN eski
                ELSE onburo[1 + floor(random() * array_length(onburo, 1))::int] END,
           'CheckIn', t.id,
           format('Giriş yapıldı · %s · Oda %s · %s %s', t.rezervasyon_no, t.oda_no, t.ad, t.soyad)
    FROM (
        SELECT r.id, r.rezervasyon_no, o.oda_no, m.ad, m.soyad,
               -- Normalde 13:30–20:00 arası; bugünkü girişlerde henüz gelmemiş saatler yerine gece yarısı ile şimdi arası
               CASE WHEN r.giris_tarihi + interval '13 hours 30 minutes' > now()
                    THEN r.giris_tarihi + random() * (now() - r.giris_tarihi::timestamptz)
                    ELSE least(r.giris_tarihi + (13.5 + random() * 6.5) * interval '1 hour', now() - interval '10 minutes')
               END AS zaman
        FROM rezervasyonlar r
        JOIN odalar o ON o.id = r.oda_id
        JOIN misafirler m ON m.id = r.misafir_id
        WHERE r.durum IN ('Konakliyor', 'Tamamlandi')
          AND r.giris_tarihi BETWEEN CURRENT_DATE - 90 AND CURRENT_DATE
    ) t;

    -- Çıkış (check-out) + fatura
    INSERT INTO islem_gecmisi (zaman, kullanici_id, islem, rezervasyon_id, aciklama)
    SELECT t.zaman,
           CASE WHEN t.zaman < ayrilis AND random() < 0.2 THEN eski
                ELSE onburo[1 + floor(random() * array_length(onburo, 1))::int] END,
           'CheckOut', t.id,
           format('Çıkış yapıldı · %s · Oda %s · Fatura %s · %s', t.rezervasyon_no, t.oda_no, t.fatura_no, sb_tl(t.toplam))
    FROM (
        SELECT r.id, r.rezervasyon_no, o.oda_no, f.fatura_no, f.toplam,
               least(r.cikis_tarihi + (9.5 + random() * 2.5) * interval '1 hour', now() - interval '5 minutes') AS zaman
        FROM rezervasyonlar r
        JOIN odalar o ON o.id = r.oda_id
        JOIN faturalar f ON f.rezervasyon_id = r.id
        WHERE r.durum = 'Tamamlandi'
          AND r.cikis_tarihi BETWEEN CURRENT_DATE - 90 AND CURRENT_DATE
    ) t;

    -- İptaller
    INSERT INTO islem_gecmisi (zaman, kullanici_id, islem, rezervasyon_id, aciklama)
    SELECT t.zaman,
           CASE WHEN t.kanal = 'Online' THEN t.misafir_kullanici
                ELSE onburo[1 + floor(random() * array_length(onburo, 1))::int] END,
           'Iptal', t.id,
           CASE WHEN t.kanal = 'Online' THEN 'Misafir online iptal etti' ELSE 'Rezervasyon iptal edildi' END
             || format(' · %s · Oda %s', t.rezervasyon_no, t.oda_no)
    FROM (
        SELECT r.id, r.kanal, r.rezervasyon_no, o.oda_no, m.kullanici_id AS misafir_kullanici,
               least(r.olusturma_tarihi + random() * greatest(r.giris_tarihi::timestamptz - r.olusturma_tarihi, interval '1 hour'),
                     now() - interval '30 minutes') AS zaman
        FROM rezervasyonlar r
        JOIN odalar o ON o.id = r.oda_id
        JOIN misafirler m ON m.id = r.misafir_id
        WHERE r.durum = 'Iptal'
    ) t
    WHERE t.zaman >= now() - interval '90 days';

    -- Ekstra hizmetler
    INSERT INTO islem_gecmisi (zaman, kullanici_id, islem, rezervasyon_id, aciklama)
    SELECT x.tarih,
           onburo[1 + floor(random() * array_length(onburo, 1))::int],
           'Ekstra', r.id,
           format('Ekstra hizmet eklendi · %s × %s · %s · %s', e.ad, x.adet, r.rezervasyon_no, sb_tl(x.adet * x.birim_fiyat))
    FROM rezervasyon_ekstralari x
    JOIN rezervasyonlar r ON r.id = x.rezervasyon_id
    JOIN ekstra_hizmetler e ON e.id = x.ekstra_hizmet_id
    WHERE x.tarih BETWEEN now() - interval '90 days' AND now();

    -- Kat hizmetleri: son 14 günde çıkışı yapılan odaların temizliği
    INSERT INTO islem_gecmisi (zaman, kullanici_id, islem, rezervasyon_id, aciklama)
    SELECT least(r.cikis_tarihi + (12 + random() * 3) * interval '1 hour', now() - interval '2 minutes'),
           katci[1 + floor(random() * array_length(katci, 1))::int],
           'OdaDurumu', NULL,
           format('Oda %s temizlendi · Temizlikte → Boş', o.oda_no)
    FROM rezervasyonlar r
    JOIN odalar o ON o.id = r.oda_id
    WHERE r.durum = 'Tamamlandi' AND r.cikis_tarihi BETWEEN CURRENT_DATE - 14 AND CURRENT_DATE - 1;

    -- Şu an arızalı odalar
    INSERT INTO islem_gecmisi (zaman, kullanici_id, islem, rezervasyon_id, aciklama)
    SELECT now() - (1 + random() * 3) * interval '1 day',
           katci[1 + floor(random() * array_length(katci, 1))::int],
           'OdaDurumu', NULL,
           format('Oda %s arızalı olarak işaretlendi · Boş → Arızalı', o.oda_no)
    FROM odalar o WHERE o.durum = 'Arizali';

    -- Yönetim işlemleri
    INSERT INTO islem_gecmisi (zaman, kullanici_id, islem, aciklama) VALUES
     (ayrilis,                            mudur, 'Personel', 'Okan Yalçın hesabı pasifleştirildi · işten ayrıldı'),
     (now() - interval '60 days 3 hours', mudur, 'Fiyat',    'Yılbaşı sezon katsayısı güncellendi · ×1,50 → ×1,60'),
     (now() - interval '20 days 5 hours', mudur, 'Fiyat',    'Suit Balkonlu taban fiyatı güncellendi · ₺11.000 → ₺11.500'),
     (now() - interval '12 days 2 hours', mudur, 'Personel', 'Mert Çelik bilgileri güncellendi · Görev: Oda Görevlisi'),
     ('2025-06-10 09:30+03',              mudur, 'Personel', 'Zeynep Öztürk personel olarak eklendi · Resepsiyon');
END $$;

DROP FUNCTION sb_tl(NUMERIC);

-- Özet
SELECT rol, count(*) AS hesap, count(*) FILTER (WHERE aktif_mi) AS aktif
FROM kullanicilar WHERE rol <> 'Misafir' GROUP BY rol ORDER BY rol;

SELECT islem, count(*) FROM islem_gecmisi GROUP BY islem ORDER BY count(*) DESC;
