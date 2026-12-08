-- =====================================================================
--  Solenna Bay Hotel & Spa — Örnek Veri
--  01_sema.sql'den SONRA çalıştırın. Her çalıştırmada tarihler bugüne
--  göre üretilir: ~18 ay geçmiş + ~2 ay gelecek rezervasyon.
--  (Geçmiş veri ML.NET doluluk tahmini modelinin eğitimi için gerekli.)
--
--  Demo hesaplar (hepsinin şifresi: 123456)
--    yonetici@solennabay.com   → Yönetici
--    neva.yildiz@solennabay.com → Resepsiyon
--    deniz.kaya@mail.com        → Misafir
-- =====================================================================

SELECT setseed(0.42);  -- her çalıştırmada aynı "rastgele" veri

-- ---------------------------------------------------------------------
-- Kullanıcılar ve personel
-- ---------------------------------------------------------------------
INSERT INTO kullanicilar (eposta, sifre_hash, rol) VALUES
 ('yonetici@solennabay.com',    crypt('123456', gen_salt('bf', 10)), 'Yonetici'),
 ('neva.yildiz@solennabay.com', crypt('123456', gen_salt('bf', 10)), 'Resepsiyon'),
 ('can.demir@solennabay.com',   crypt('123456', gen_salt('bf', 10)), 'Resepsiyon'),
 ('deniz.kaya@mail.com',        crypt('123456', gen_salt('bf', 10)), 'Misafir');

INSERT INTO personel (kullanici_id, ad, soyad, telefon, eposta, gorev, ise_baslama_tarihi) VALUES
 (1, 'Selin',  'Arıkan', '0532 410 22 10', 'yonetici@solennabay.com',    'Genel Müdür',          '2019-03-01'),
 (2, 'Neva',   'Yıldız', '0533 218 47 65', 'neva.yildiz@solennabay.com', 'Ön Büro Şefi',         '2021-05-15'),
 (3, 'Can',    'Demir',  '0535 904 13 28', 'can.demir@solennabay.com',   'Resepsiyon Görevlisi', '2023-04-01');

-- ---------------------------------------------------------------------
-- Oda tipleri
-- ---------------------------------------------------------------------
INSERT INTO oda_tipleri (ad, kategori, kapasite, metrekare, taban_fiyat, aciklama, ozellikler) VALUES
 ('Standart Bahçe Manzaralı', 'Standart', 2, 24,  3900, 'Bahçeye bakan terası ile sakin ve ferah bir oda.',
    ARRAY['Queen yatak','Bahçe terası','Klima','Wi-Fi','Minibar']),
 ('Deluxe Deniz Manzaralı',   'Deluxe',   2, 32,  6800, 'Ege''ye bakan balkonu ile otelin en çok tercih edilen odası.',
    ARRAY['King yatak','Balkon','Deniz manzarası','Klima','Wi-Fi','Minibar','Kahve makinesi']),
 ('Aile Odası Deniz Manzaralı','Aile',    4, 40,  8200, 'Bir çift kişilik ve iki tek kişilik yatağıyla geniş aileler için.',
    ARRAY['1 çift + 2 tek yatak','Balkon','Deniz manzarası','Çocuk yatağı','Klima','Wi-Fi']),
 ('Suit Balkonlu',            'Suit',     3, 58, 11500, 'Oturma alanı, jakuzi ve geniş balkonuyla ayrıcalıklı konaklama.',
    ARRAY['King yatak','Oturma alanı','Jakuzi','Geniş balkon','Deniz manzarası','Kahvaltı dahil','Klima','Wi-Fi']);

-- ---------------------------------------------------------------------
-- Odalar: 5 kat × 24 oda = 120 oda
--   1. kat: 24 Standart (bahçe)
--   2. kat: 16 Standart (bahçe) + 8 Aile (deniz)
--   3. kat: 24 Deluxe (deniz)
--   4. kat: 16 Deluxe (deniz) + 8 Aile (deniz)
--   5. kat: 24 Suit (deniz)
-- ---------------------------------------------------------------------
INSERT INTO odalar (oda_no, kat, oda_tipi_id, manzara)
SELECT k * 100 + n,
       k,
       CASE WHEN k = 1 THEN 1
            WHEN k = 2 AND n <= 16 THEN 1
            WHEN k = 2 THEN 3
            WHEN k = 3 THEN 2
            WHEN k = 4 AND n <= 16 THEN 2
            WHEN k = 4 THEN 3
            ELSE 4 END,
       CASE WHEN k = 1 OR (k = 2 AND n <= 16) THEN 'Bahce' ELSE 'Deniz' END
FROM generate_series(1, 5) k, generate_series(1, 24) n;

-- ---------------------------------------------------------------------
-- Sezon fiyatları (geçen yıl, bu yıl, gelecek yıl)
-- ---------------------------------------------------------------------
INSERT INTO sezon_fiyatlari (ad, baslangic, bitis, carpan)
SELECT s.ad, make_date(y, s.ay1, s.gun1), make_date(y + s.yil_kaydir, s.ay2, s.gun2), s.carpan
FROM generate_series(extract(year FROM CURRENT_DATE)::int - 2, extract(year FROM CURRENT_DATE)::int + 1) y,
     (VALUES ('Kış',          1,  3,  3, 31, 0, 0.85),
             ('Bahar',        4,  1,  5, 31, 0, 1.10),
             ('Yaz',          6,  1,  9, 15, 0, 1.40),
             ('Sonbahar',     9, 16, 12, 27, 0, 1.00),
             ('Yılbaşı',     12, 28,  1,  2, 1, 1.60)) AS s(ad, ay1, gun1, ay2, gun2, yil_kaydir, carpan);

-- ---------------------------------------------------------------------
-- Ekstra hizmetler
-- ---------------------------------------------------------------------
INSERT INTO ekstra_hizmetler (ad, kategori, fiyat) VALUES
 ('Havalimanı Transferi',        'Transfer', 1400),
 ('Spa Paketi (2 kişi)',          'Spa',      3200),
 ('Ege Masajı 60 dk',             'Spa',      1800),
 ('Gün Batımı Akşam Yemeği',      'Restoran', 4500),
 ('Oda Servisi',                  'Restoran',  650),
 ('Minibar',                      'Minibar',   350),
 ('Geç Çıkış (16:00)',            'GecCikis',  900),
 ('Tekne Turu',                   'Diger',    2500);

-- ---------------------------------------------------------------------
-- Misafirler: 1 demo misafir + 350 rastgele misafir
-- ---------------------------------------------------------------------
INSERT INTO misafirler (kullanici_id, ad, soyad, tc_kimlik_no, telefon, eposta, dogum_tarihi, vip_mi)
VALUES (4, 'Deniz', 'Kaya', '24817365102', '0532 555 12 34', 'deniz.kaya@mail.com', '1998-06-14', FALSE);

INSERT INTO misafirler (ad, soyad, tc_kimlik_no, pasaport_no, uyruk, telefon, eposta, dogum_tarihi, vip_mi)
SELECT ad, soyad,
       CASE WHEN yabanci THEN NULL ELSE (floor(random() * 9 + 1)::bigint * 10000000000 + floor(random() * 9999999999)::bigint)::text END,
       CASE WHEN yabanci THEN upper(substr(md5(random()::text), 1, 2)) || floor(random() * 8999999 + 1000000)::text END,
       CASE WHEN yabanci THEN uyruk ELSE 'Türkiye' END,
       '05' || (30 + floor(random() * 26))::int || ' ' || lpad(floor(random() * 1000)::text, 3, '0') || ' ' ||
             lpad(floor(random() * 100)::text, 2, '0') || ' ' || lpad(floor(random() * 100)::text, 2, '0'),
       lower(translate(ad || '.' || soyad, 'çğıöşüÇĞİÖŞÜ ', 'cgiosuCGIOSU')) || i || '@mail.com',
       CURRENT_DATE - (floor(random() * 50 * 365) + 20 * 365)::int,
       random() < 0.06
FROM (
  SELECT i, yabanci, x.uyruk,
         CASE WHEN yabanci THEN x.ad ELSE (ARRAY['Ahmet','Mehmet','Ayşe','Fatma','Zeynep','Emre','Burak','Elif','Merve','Can',
              'Ece','Kerem','Selin','Mert','Deniz','Cem','Derya','Oğuz','Gizem','Hakan','Tuba','Barış','Irmak','Kaan','Sevgi',
              'Onur','Pınar','Umut','Yasemin','Serkan'])[1 + floor(random() * 30)::int] END AS ad,
         CASE WHEN yabanci THEN x.soyad ELSE (ARRAY['Yılmaz','Kaya','Demir','Şahin','Çelik','Yıldız','Yıldırım','Öztürk',
              'Aydın','Özdemir','Arslan','Doğan','Kılıç','Aslan','Çetin','Kara','Koç','Kurt','Özkan','Şimşek','Polat','Erdem',
              'Tekin','Acar','Güneş','Bulut','Aksoy','Karaca','Ünal','Taş'])[1 + floor(random() * 30)::int] END AS soyad
  FROM (SELECT i, random() < 0.25 AS yabanci FROM generate_series(1, 350) i) g
  CROSS JOIN LATERAL (
    SELECT * FROM (VALUES ('Sophie','Laurent','Fransa'), ('Jonas','Müller','Almanya'), ('Emma','Schmidt','Almanya'),
                          ('Oliver','Smith','Birleşik Krallık'), ('Amelia','Brown','Birleşik Krallık'),
                          ('Marco','Rossi','İtalya'), ('Giulia','Russo','İtalya'), ('Lars','Lindqvist','İsveç'),
                          ('Anna','Petrova','Rusya'), ('Jan','Novak','Çekya'), ('Sara','Jensen','Danimarka'),
                          ('Lucas','Weber','Hollanda'), ('Chloé','Martin','Fransa'), ('Liam','Murphy','İrlanda'),
                          ('Noah','Fischer','Avusturya'), ('Elena','García','İspanya')) v(ad, soyad, uyruk)
    ORDER BY random() + g.i * 0 LIMIT 1) x
) t;

-- ---------------------------------------------------------------------
-- Rezervasyonlar: her oda için zaman çizelgesi boyunca ilerleyerek
-- üretilir (bu yüzden asla çakışmaz). Yazın doluluk yüksek, kışın düşük.
-- ---------------------------------------------------------------------
DO $$
DECLARE
    oda        RECORD;
    gun        DATE;
    bitis_sin  DATE := CURRENT_DATE + 75;
    gece       INT;
    bosluk     INT;
    ay         INT;
    yogunluk   NUMERIC;
    carpan     NUMERIC;
    fiyat      NUMERIC;
    yetiskin_s INT;
    cocuk_s    INT;
    durum_s    TEXT;
    misafir_s  INT;
    min_m      INT;
    max_m      INT;
BEGIN
    SELECT min(id), max(id) INTO min_m, max_m FROM misafirler;

    FOR oda IN SELECT o.id, t.taban_fiyat, t.kapasite, t.kategori FROM odalar o JOIN oda_tipleri t ON t.id = o.oda_tipi_id LOOP
        gun := CURRENT_DATE - 540 + floor(random() * 5)::int;

        WHILE gun < bitis_sin LOOP
            ay := extract(month FROM gun);
            -- Aylara göre doluluk eğilimi (0–1). Ağustos en yoğun, Ocak–Şubat en sakin.
            yogunluk := (ARRAY[0.35,0.35,0.45,0.60,0.75,0.90,0.97,0.98,0.85,0.70,0.45,0.50])[ay];
            -- Hafta sonu girişleri biraz daha olası
            IF extract(isodow FROM gun) IN (5, 6) THEN yogunluk := least(yogunluk + 0.08, 0.99); END IF;
            -- Gelecek tarihler henüz tam dolmamış olur
            IF gun > CURRENT_DATE THEN yogunluk := yogunluk * greatest(0.35, 1 - (gun - CURRENT_DATE) / 90.0); END IF;

            IF random() < yogunluk THEN
                gece := CASE WHEN ay BETWEEN 6 AND 9 THEN 3 + floor(random() * 6)::int
                             ELSE 1 + floor(random() * 4)::int END;

                SELECT coalesce(max(sf.carpan), 1.0) INTO carpan
                FROM sezon_fiyatlari sf WHERE gun BETWEEN sf.baslangic AND sf.bitis;
                fiyat := round(oda.taban_fiyat * carpan / 50) * 50;

                yetiskin_s := least(oda.kapasite, 1 + floor(random() * 2)::int + CASE WHEN oda.kategori = 'Aile' THEN 0 ELSE 0 END);
                cocuk_s    := CASE WHEN oda.kategori = 'Aile' THEN floor(random() * 3)::int ELSE 0 END;

                durum_s := CASE
                    WHEN gun + gece < CURRENT_DATE  THEN CASE WHEN random() < 0.04 THEN 'Iptal' ELSE 'Tamamlandi' END
                    WHEN gun = CURRENT_DATE AND random() < 0.6 THEN 'Onayli'  -- bugün gelecek, henüz check-in yapmamış
                    WHEN gun <= CURRENT_DATE        THEN 'Konakliyor'  -- bugün çıkacaklar da henüz içeride
                    WHEN random() < 0.18            THEN 'Opsiyonlu'
                    ELSE 'Onayli' END;

                misafir_s := min_m + 1 + floor(random() * (max_m - min_m))::int;

                INSERT INTO rezervasyonlar (rezervasyon_no, misafir_id, oda_id, giris_tarihi, cikis_tarihi, yetiskin, cocuk,
                                            durum, kanal, gecelik_fiyat, toplam_tutar, olusturan_kullanici_id, olusturma_tarihi)
                VALUES ('SB-' || extract(year FROM gun) || '-' || lpad(nextval('rezervasyon_no_seq')::text, 5, '0'),
                        misafir_s, oda.id, gun, gun + gece, yetiskin_s, cocuk_s, durum_s,
                        CASE WHEN random() < 0.55 THEN 'Online' ELSE 'Resepsiyon' END,
                        fiyat, fiyat * gece,
                        CASE WHEN random() < 0.5 THEN 2 ELSE 3 END,
                        (gun - (3 + floor(random() * 60))::int)::timestamptz);

                bosluk := CASE WHEN random() < yogunluk THEN 0 ELSE 1 + floor(random() * 4)::int END;
                gun := gun + gece + bosluk;
            ELSE
                gun := gun + 1;
            END IF;
        END LOOP;
    END LOOP;
END $$;

-- İptal edilen rezervasyonların tutarı tahsil edilmez
UPDATE rezervasyonlar SET notlar = 'Misafir tarafından iptal edildi.' WHERE durum = 'Iptal';

-- Demo misafir Deniz Kaya'ya ~12 gün sonrası için bir Deluxe rezervasyonu ver
UPDATE rezervasyonlar SET misafir_id = 1, yetiskin = 2, kanal = 'Online', durum = 'Onayli',
       notlar = 'Balayı — odaya karşılama ikramı.'
WHERE id = (SELECT r.id FROM rezervasyonlar r JOIN odalar o ON o.id = r.oda_id
            WHERE o.oda_tipi_id = 2 AND r.giris_tarihi BETWEEN CURRENT_DATE + 10 AND CURRENT_DATE + 16
              AND r.durum IN ('Onayli', 'Opsiyonlu')
            ORDER BY r.giris_tarihi, r.id LIMIT 1);

-- Deniz Kaya'nın geçmiş konaklamaları
UPDATE rezervasyonlar SET misafir_id = 1, yetiskin = 2
WHERE id IN (
    SELECT DISTINCT ON (hedef) r.id
    FROM unnest(ARRAY[CURRENT_DATE - 480, CURRENT_DATE - 160]) hedef
    JOIN rezervasyonlar r ON r.durum = 'Tamamlandi' AND r.giris_tarihi BETWEEN hedef AND hedef + 7
    JOIN odalar o ON o.id = r.oda_id AND o.manzara = 'Deniz'
    ORDER BY hedef, r.giris_tarihi);

-- ---------------------------------------------------------------------
-- Ekstralar: tamamlanan ve devam eden konaklamaların bir kısmına
-- ---------------------------------------------------------------------
INSERT INTO rezervasyon_ekstralari (rezervasyon_id, ekstra_hizmet_id, adet, birim_fiyat, tarih)
SELECT r.id, e.id, 1 + floor(random() * 2)::int, e.fiyat,
       (r.giris_tarihi + floor(random() * (r.cikis_tarihi - r.giris_tarihi))::int)::timestamptz + interval '19 hours'
FROM rezervasyonlar r
CROSS JOIN LATERAL (SELECT id, fiyat FROM ekstra_hizmetler ORDER BY random() + r.id * 0 LIMIT 1 + floor(random() * 2)::int) e
WHERE r.durum IN ('Tamamlandi', 'Konakliyor') AND random() < 0.45;

-- ---------------------------------------------------------------------
-- Faturalar: tamamlanan konaklamalar (KDV %10)
-- ---------------------------------------------------------------------
INSERT INTO faturalar (rezervasyon_id, fatura_no, ara_toplam, kdv_orani, kdv, toplam, kesim_tarihi)
SELECT r.id,
       'FT-' || extract(year FROM r.cikis_tarihi) || '-' || lpad(nextval('fatura_no_seq')::text, 6, '0'),
       t.ara, 0.10, round(t.ara * 0.10, 2), round(t.ara * 1.10, 2),
       r.cikis_tarihi::timestamptz + interval '11 hours'
FROM rezervasyonlar r
CROSS JOIN LATERAL (
    SELECT r.toplam_tutar + coalesce((SELECT sum(adet * birim_fiyat) FROM rezervasyon_ekstralari x WHERE x.rezervasyon_id = r.id), 0) AS ara
) t
WHERE r.durum = 'Tamamlandi'
ORDER BY r.cikis_tarihi;

-- ---------------------------------------------------------------------
-- Ödemeler
--   Tamamlanan: faturanın tamamı
--   Onaylı / konaklayan: %30 ön ödeme
-- ---------------------------------------------------------------------
INSERT INTO odemeler (rezervasyon_id, tutar, yontem, tarih)
SELECT f.rezervasyon_id, f.toplam,
       (ARRAY['Kart','Kart','Kart','Nakit','Havale'])[1 + floor(random() * 5)::int],
       f.kesim_tarihi
FROM faturalar f;

INSERT INTO odemeler (rezervasyon_id, tutar, yontem, tarih)
SELECT r.id, round(r.toplam_tutar * 0.30, 2),
       CASE WHEN r.kanal = 'Online' THEN 'Online' ELSE 'Kart' END,
       r.olusturma_tarihi
FROM rezervasyonlar r
WHERE r.durum IN ('Onayli', 'Konakliyor');

-- ---------------------------------------------------------------------
-- Oda durumları: bugün konaklama olan odalar dolu, birkaç oda temizlikte/arızalı
-- ---------------------------------------------------------------------
UPDATE odalar SET durum = 'Dolu'
WHERE id IN (SELECT oda_id FROM rezervasyonlar WHERE durum = 'Konakliyor');

UPDATE odalar SET durum = 'Temizlikte'
WHERE id IN (SELECT id FROM odalar WHERE durum = 'Bos' ORDER BY random() LIMIT 6);

UPDATE odalar SET durum = 'Arizali'
WHERE id IN (SELECT id FROM odalar WHERE durum = 'Bos' ORDER BY random() LIMIT 2);

UPDATE misafirler SET vip_mi = TRUE, notlar = 'Düzenli misafir, deniz manzaralı oda tercih ediyor.'
WHERE id IN (SELECT misafir_id FROM rezervasyonlar GROUP BY misafir_id ORDER BY count(*) DESC LIMIT 10);

-- Özet
SELECT 'odalar' AS tablo, count(*) FROM odalar
UNION ALL SELECT 'misafirler', count(*) FROM misafirler
UNION ALL SELECT 'rezervasyonlar', count(*) FROM rezervasyonlar
UNION ALL SELECT 'faturalar', count(*) FROM faturalar
UNION ALL SELECT 'odemeler', count(*) FROM odemeler;
