using Microsoft.EntityFrameworkCore;
using Npgsql;
using SolennaBay.Data;
using SolennaBay.Models;

namespace SolennaBay.Services;

/// <summary>Arama sonucunda bulunan boş oda ve konaklama fiyatı.</summary>
public record UygunOda(Oda Oda, decimal Toplam, int Gece);

public record YeniRezervasyonIstegi(
    int MisafirId, int OdaId, DateOnly Giris, DateOnly Cikis, int Yetiskin, int Cocuk,
    bool Opsiyonlu, decimal OnOdeme, OdemeYontemi Yontem, string? Notlar,
    RezervasyonKanali Kanal = RezervasyonKanali.Resepsiyon);

public record GunlukHareketler(
    List<Rezervasyon> Gelecekler,      // bugün (veya gecikmiş) giriş bekleyenler
    List<Rezervasyon> Ayrilacaklar,    // bugün çıkışı olan / çıkışı geçmiş konaklayanlar
    List<Rezervasyon> Konaklayanlar);  // içeride olan diğer misafirler

/// <summary>İş kurallarını ihlal eden işlemlerde fırlatılır; mesajı doğrudan kullanıcıya gösterilir.</summary>
public class IsKuraliHatasi : Exception
{
    public IsKuraliHatasi(string mesaj) : base(mesaj) { }
}

/// <summary>
/// Rezervasyonla ilgili tüm işlemler: arama, oluşturma, check-in, ekstra, ödeme, check-out, iptal.
/// Arayüzden bağımsızdır; ViewModel'ler yalnızca bu sınıfı çağırır.
/// </summary>
public class RezervasyonServisi
{
    public static DateOnly Bugun => DateOnly.FromDateTime(DateTime.Today);

    // ------------------------------------------------------------------ Arama

    /// <summary>Verilen tarihlerde boş, arızalı olmayan ve kişi sayısına uygun odalar (fiyatlarıyla).</summary>
    public async Task<List<UygunOda>> UygunOdalarAsync(DateOnly giris, DateOnly cikis, int yetiskin, int cocuk)
    {
        if (cikis <= giris)
            throw new IsKuraliHatasi(Dil.T("Çıkış tarihi giriş tarihinden sonra olmalı."));

        await using var db = new OtelDbContext();

        var doluOdalar = await db.Rezervasyonlar
            .Where(r => r.Durum != RezervasyonDurumu.Iptal && r.GirisTarihi < cikis && r.CikisTarihi > giris)
            .Select(r => r.OdaId)
            .Distinct()
            .ToListAsync();

        var odalar = await db.Odalar.AsNoTracking()
            .Include(o => o.OdaTipi)
            .Where(o => o.Durum != OdaDurumu.Arizali && !doluOdalar.Contains(o.Id))
            .OrderBy(o => o.OdaNo)
            .ToListAsync();

        IFiyatHesaplayici fiyat = await SezonFiyatHesaplayici.OlusturAsync();
        int gece = cikis.DayNumber - giris.DayNumber;

        return odalar
            .Where(o => o.OdaTipi.KapasiteyeUygunMu(yetiskin, cocuk))
            .Select(o => new UygunOda(o, fiyat.ToplamFiyat(o.OdaTipi, giris, cikis, yetiskin, cocuk), gece))
            .ToList();
    }

    public async Task<List<Misafir>> MisafirAraAsync(string metin)
    {
        metin = metin.Trim();
        if (metin.Length < 2) return new List<Misafir>();

        var desen = $"%{metin}%";
        await using var db = new OtelDbContext();
        return await db.Misafirler.AsNoTracking()
            .Where(m => EF.Functions.ILike(m.Ad + " " + m.Soyad, desen)
                        || EF.Functions.ILike(m.TcKimlikNo ?? "", desen)
                        || EF.Functions.ILike(m.PasaportNo ?? "", desen)
                        || EF.Functions.ILike(m.Telefon ?? "", desen)
                        || EF.Functions.ILike(m.Eposta ?? "", desen))
            .OrderBy(m => m.Ad).ThenBy(m => m.Soyad)
            .Take(20)
            .ToListAsync();
    }

    public async Task<Misafir> MisafirEkleAsync(Misafir misafir)
    {
        await using var db = new OtelDbContext();
        db.Misafirler.Add(misafir);
        IslemGunlugu.Ekle(db, IslemTuru.Misafir, $"Yeni misafir kaydı · {misafir.AdSoyad} · {misafir.Uyruk}");
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
        {
            throw new IsKuraliHatasi(Dil.T("Bu T.C. kimlik numarasıyla kayıtlı bir misafir zaten var. Arama kutusundan bulabilirsiniz."));
        }
        return misafir;
    }

    // ------------------------------------------------------------------ Oluşturma

    public async Task<Rezervasyon> RezervasyonOlusturAsync(YeniRezervasyonIstegi istek)
    {
        await using var db = new OtelDbContext();

        var oda = await db.Odalar.Include(o => o.OdaTipi).FirstAsync(o => o.Id == istek.OdaId);
        if (!oda.OdaTipi.KapasiteyeUygunMu(istek.Yetiskin, istek.Cocuk))
            throw new IsKuraliHatasi(Dil.F("Bu oda en fazla {0} kişiliktir.", oda.OdaTipi.Kapasite));

        // Fiyat her zaman sunucu tarafında yeniden hesaplanır
        IFiyatHesaplayici fiyat = await SezonFiyatHesaplayici.OlusturAsync();
        var toplam = fiyat.ToplamFiyat(oda.OdaTipi, istek.Giris, istek.Cikis, istek.Yetiskin, istek.Cocuk);
        int gece = istek.Cikis.DayNumber - istek.Giris.DayNumber;

        var rezervasyon = new Rezervasyon
        {
            MisafirId = istek.MisafirId,
            OdaId = istek.OdaId,
            GirisTarihi = istek.Giris,
            CikisTarihi = istek.Cikis,
            Yetiskin = (short)istek.Yetiskin,
            Cocuk = (short)istek.Cocuk,
            Durum = istek.Opsiyonlu ? RezervasyonDurumu.Opsiyonlu : RezervasyonDurumu.Onayli,
            Kanal = istek.Kanal,
            GecelikFiyat = Math.Round(toplam / gece, 2),
            ToplamTutar = toplam,
            OlusturanKullaniciId = Oturum.Kullanici?.Id,
            Notlar = string.IsNullOrWhiteSpace(istek.Notlar) ? null : istek.Notlar.Trim()
        };

        if (istek.OnOdeme > 0)
            rezervasyon.Odemeler.Add(new Odeme { Tutar = istek.OnOdeme, Yontem = istek.Yontem });

        db.Rezervasyonlar.Add(rezervasyon);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23P01" })
        {
            // Veritabanındaki EXCLUDE kısıtı devreye girdi: bu arada başka biri aynı odayı ayırmış
            throw new IsKuraliHatasi(Dil.T("Bu oda seçilen tarihlerde başka bir rezervasyonla çakışıyor. Lütfen başka bir oda seçin."));
        }

        // Rezervasyon numarası veritabanında üretildiği için geçmiş kaydı kayıttan sonra eklenir
        var baslik = istek.Kanal == RezervasyonKanali.Online ? "Online rezervasyon" : "Rezervasyon oluşturuldu";
        IslemGunlugu.Ekle(db, IslemTuru.Rezervasyon,
            $"{baslik} · {rezervasyon.RezervasyonNo} · Oda {oda.OdaNo} · {gece} gece · {IslemGunlugu.TL(toplam)}", rezervasyon.Id);
        if (istek.OnOdeme > 0)
            IslemGunlugu.Ekle(db, IslemTuru.Odeme,
                $"Ön ödeme alındı · {rezervasyon.RezervasyonNo} · {IslemGunlugu.TL(istek.OnOdeme)} · {istek.Yontem}", rezervasyon.Id);
        await db.SaveChangesAsync();

        return rezervasyon;
    }

    // ------------------------------------------------------------------ Listeleme

    public async Task<List<Rezervasyon>> ListeleAsync(string? arama, RezervasyonDurumu? durum)
    {
        await using var db = new OtelDbContext();
        IQueryable<Rezervasyon> q = db.Rezervasyonlar.AsNoTracking()
            .Include(r => r.Misafir)
            .Include(r => r.Oda).ThenInclude(o => o.OdaTipi);

        if (durum is not null)
            q = q.Where(r => r.Durum == durum);

        if (!string.IsNullOrWhiteSpace(arama))
        {
            var metin = arama.Trim();
            var desen = $"%{metin}%";
            q = q.Where(r => EF.Functions.ILike(r.RezervasyonNo, desen)
                             || EF.Functions.ILike(r.Misafir.Ad + " " + r.Misafir.Soyad, desen)
                             || r.Oda.OdaNo == metin);
            return await q.OrderByDescending(r => r.GirisTarihi).Take(200).ToListAsync();
        }

        if (durum is null)
        {
            // Varsayılan görünüm: geçen haftadan itibaren, yakın tarihler önce
            var sinir = Bugun.AddDays(-7);
            return await q.Where(r => r.CikisTarihi >= sinir)
                          .OrderBy(r => r.GirisTarihi).ThenBy(r => r.Oda.OdaNo)
                          .Take(200).ToListAsync();
        }

        return await q.OrderByDescending(r => r.GirisTarihi).Take(200).ToListAsync();
    }

    public async Task<Rezervasyon> DetayGetirAsync(int id)
    {
        await using var db = new OtelDbContext();
        return await db.Rezervasyonlar.AsNoTracking()
            .Include(r => r.Misafir)
            .Include(r => r.Oda).ThenInclude(o => o.OdaTipi)
            .Include(r => r.Ekstralar).ThenInclude(e => e.EkstraHizmet)
            .Include(r => r.Odemeler)
            .Include(r => r.Fatura)
            .AsSplitQuery()
            .FirstAsync(r => r.Id == id);
    }

    public async Task<GunlukHareketler> GunlukHareketlerAsync()
    {
        var bugun = Bugun;
        await using var db = new OtelDbContext();

        var liste = await db.Rezervasyonlar.AsNoTracking()
            .Include(r => r.Misafir)
            .Include(r => r.Oda).ThenInclude(o => o.OdaTipi)
            .Where(r => r.Durum == RezervasyonDurumu.Konakliyor
                        || ((r.Durum == RezervasyonDurumu.Onayli || r.Durum == RezervasyonDurumu.Opsiyonlu)
                            && r.GirisTarihi <= bugun && r.CikisTarihi > bugun))
            .OrderBy(r => r.Oda.OdaNo)
            .ToListAsync();

        return new GunlukHareketler(
            liste.Where(r => r.Durum != RezervasyonDurumu.Konakliyor).ToList(),
            liste.Where(r => r.Durum == RezervasyonDurumu.Konakliyor && r.CikisTarihi <= bugun).ToList(),
            liste.Where(r => r.Durum == RezervasyonDurumu.Konakliyor && r.CikisTarihi > bugun).ToList());
    }

    public async Task<List<EkstraHizmet>> EkstraHizmetlerAsync()
    {
        await using var db = new OtelDbContext();
        return await db.EkstraHizmetler.AsNoTracking().Where(e => e.AktifMi).OrderBy(e => e.Ad).ToListAsync();
    }

    // ------------------------------------------------------------------ İşlemler

    public async Task CheckInAsync(int id)
    {
        await using var db = new OtelDbContext();
        var r = await db.Rezervasyonlar.Include(x => x.Oda).Include(x => x.Misafir).FirstAsync(x => x.Id == id);

        if (r.Durum is not (RezervasyonDurumu.Onayli or RezervasyonDurumu.Opsiyonlu))
            throw new IsKuraliHatasi(Dil.T("Sadece onaylı veya opsiyonlu rezervasyonlara giriş yapılabilir."));
        if (r.GirisTarihi > Bugun)
            throw new IsKuraliHatasi(Dil.F("Giriş tarihi {0:dd.MM.yyyy}; erken giriş yapılamaz.", r.GirisTarihi));
        if (r.Oda.Durum == OdaDurumu.Arizali)
            throw new IsKuraliHatasi(Dil.T("Oda arızalı olarak işaretli. Önce arızayı giderin veya misafiri başka odaya alın."));

        r.Durum = RezervasyonDurumu.Konakliyor;
        r.Oda.Durum = OdaDurumu.Dolu;
        var kanal = Oturum.Kullanici?.PersonelMi == false ? "Online giriş yapıldı" : "Giriş yapıldı";
        IslemGunlugu.Ekle(db, IslemTuru.CheckIn, $"{kanal} · {r.RezervasyonNo} · Oda {r.Oda.OdaNo} · {r.Misafir.AdSoyad}", r.Id);
        await db.SaveChangesAsync();
    }

    /// <param name="girisOncesiIzinli">Misafir uygulamasından: henüz gelmemiş misafir de hizmet ekleyebilir (transfer, spa…).</param>
    public async Task EkstraEkleAsync(int rezervasyonId, int hizmetId, int adet, bool girisOncesiIzinli = false)
    {
        if (adet < 1) throw new IsKuraliHatasi(Dil.T("Adet en az 1 olmalı."));

        await using var db = new OtelDbContext();
        var r = await db.Rezervasyonlar.FirstAsync(x => x.Id == rezervasyonId);
        bool uygun = r.Durum == RezervasyonDurumu.Konakliyor
                     || (girisOncesiIzinli && r.Durum is RezervasyonDurumu.Onayli or RezervasyonDurumu.Opsiyonlu);
        if (!uygun)
            throw new IsKuraliHatasi(Dil.T("Bu rezervasyona ekstra hizmet eklenemez."));

        var hizmet = await db.EkstraHizmetler.FirstAsync(h => h.Id == hizmetId);
        db.RezervasyonEkstralari.Add(new RezervasyonEkstrasi
        {
            RezervasyonId = rezervasyonId,
            EkstraHizmetId = hizmetId,
            Adet = (short)adet,
            BirimFiyat = hizmet.Fiyat // eklendiği andaki fiyat sabitlenir
        });
        var kim = Oturum.Kullanici?.PersonelMi == false ? "Misafir talep etti" : "Ekstra hizmet eklendi";
        IslemGunlugu.Ekle(db, IslemTuru.Ekstra,
            $"{kim} · {hizmet.Ad} × {adet} · {r.RezervasyonNo} · {IslemGunlugu.TL(hizmet.Fiyat * adet)}", r.Id);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Yanlışlıkla eklenen ekstra hizmeti hesaptan siler. Fatura kesildikten (çıkış) ya da iptalden sonra
    /// hesap kapandığı için silinemez.
    /// </summary>
    public async Task EkstraSilAsync(int rezervasyonId, int ekstraId)
    {
        await using var db = new OtelDbContext();
        var x = await db.RezervasyonEkstralari
            .Include(e => e.Rezervasyon)
            .Include(e => e.EkstraHizmet)
            .FirstOrDefaultAsync(e => e.Id == ekstraId && e.RezervasyonId == rezervasyonId)
            ?? throw new IsKuraliHatasi(Dil.T("Hizmet kaydı bulunamadı; sayfa yenilenmiş olabilir."));

        if (x.Rezervasyon.Durum is RezervasyonDurumu.Tamamlandi or RezervasyonDurumu.Iptal)
            throw new IsKuraliHatasi(Dil.T("Hesabı kapanmış (çıkışı yapılmış ya da iptal edilmiş) rezervasyondan hizmet silinemez."));

        db.RezervasyonEkstralari.Remove(x);
        IslemGunlugu.Ekle(db, IslemTuru.Ekstra,
            $"Ekstra hizmet silindi · {x.EkstraHizmet.Ad} × {x.Adet} · {x.Rezervasyon.RezervasyonNo} · {IslemGunlugu.TL(x.Tutar)}",
            rezervasyonId);
        await db.SaveChangesAsync();
    }

    public async Task OdemeAlAsync(int rezervasyonId, decimal tutar, OdemeYontemi yontem)
    {
        if (tutar <= 0) throw new IsKuraliHatasi(Dil.T("Ödeme tutarı sıfırdan büyük olmalı."));

        await using var db = new OtelDbContext();
        var r = await db.Rezervasyonlar.FirstAsync(x => x.Id == rezervasyonId);
        if (r.Durum is RezervasyonDurumu.Iptal or RezervasyonDurumu.Tamamlandi)
            throw new IsKuraliHatasi(Dil.T("İptal edilmiş veya tamamlanmış rezervasyona ödeme alınamaz."));

        db.Odemeler.Add(new Odeme { RezervasyonId = rezervasyonId, Tutar = tutar, Yontem = yontem });
        IslemGunlugu.Ekle(db, IslemTuru.Odeme, $"Ödeme alındı · {r.RezervasyonNo} · {IslemGunlugu.TL(tutar)} · {yontem}", r.Id);
        await db.SaveChangesAsync();
    }

    public async Task IptalEtAsync(int id)
    {
        await using var db = new OtelDbContext();
        var r = await db.Rezervasyonlar.FirstAsync(x => x.Id == id);
        if (r.Durum is not (RezervasyonDurumu.Onayli or RezervasyonDurumu.Opsiyonlu))
            throw new IsKuraliHatasi(Dil.T("Sadece henüz giriş yapılmamış rezervasyonlar iptal edilebilir."));

        r.Durum = RezervasyonDurumu.Iptal;
        var kim = Oturum.Kisi?.AdSoyad ?? "personel";
        r.Notlar = $"{r.Notlar} [{DateTime.Now:dd.MM.yyyy HH:mm} · {kim} tarafından iptal edildi]".Trim();
        var baslik = Oturum.Kullanici?.PersonelMi == false ? "Misafir online iptal etti" : "Rezervasyon iptal edildi";
        IslemGunlugu.Ekle(db, IslemTuru.Iptal, $"{baslik} · {r.RezervasyonNo}", r.Id);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Çıkış: (erken çıkışta) konaklama yeniden hesaplanır, fatura kesilir, kalan tutar tahsil edilir,
    /// rezervasyon tamamlanır ve oda temizliğe gönderilir. Hepsi tek işlem (transaction) içinde.
    /// </summary>
    /// <returns>Kesilen faturanın id'si</returns>
    public async Task<int> CheckOutAsync(int id, OdemeYontemi kalanIcinYontem)
    {
        await using var db = new OtelDbContext();
        await using var islem = await db.Database.BeginTransactionAsync();

        var r = await db.Rezervasyonlar
            .Include(x => x.Oda)
            .Include(x => x.Ekstralar)
            .Include(x => x.Odemeler)
            .FirstAsync(x => x.Id == id);

        if (r.Durum != RezervasyonDurumu.Konakliyor)
            throw new IsKuraliHatasi(Dil.T("Sadece konaklayan misafirler için çıkış yapılabilir."));

        var bugun = Bugun;
        if (bugun > r.GirisTarihi && bugun < r.CikisTarihi)
        {
            // Erken çıkış: sadece kalınan geceler ücretlendirilir
            r.CikisTarihi = bugun;
            r.ToplamTutar = r.GecelikFiyat * r.GeceSayisi;
        }

        var fatura = Fatura.Olustur(r);
        db.Faturalar.Add(fatura);

        var kalan = fatura.Toplam - r.OdenenTutar;
        if (kalan > 0)
            db.Odemeler.Add(new Odeme { RezervasyonId = r.Id, Tutar = kalan, Yontem = kalanIcinYontem });

        r.Durum = RezervasyonDurumu.Tamamlandi;
        r.Oda.Durum = OdaDurumu.Temizlikte;

        await db.SaveChangesAsync();

        // Fatura numarası veritabanında üretilir; geçmiş kaydı aynı transaction içinde ardından yazılır
        IslemGunlugu.Ekle(db, IslemTuru.CheckOut,
            $"Çıkış yapıldı · {r.RezervasyonNo} · Oda {r.Oda.OdaNo} · Fatura {fatura.FaturaNo} · {IslemGunlugu.TL(fatura.Toplam)}", r.Id);
        await db.SaveChangesAsync();
        await islem.CommitAsync();
        return fatura.Id;
    }

    // ------------------------------------------------------------------ Faturalar

    public async Task<List<Fatura>> FaturalariListeleAsync(string? arama)
    {
        await using var db = new OtelDbContext();
        IQueryable<Fatura> q = db.Faturalar.AsNoTracking()
            .Include(f => f.Rezervasyon).ThenInclude(r => r.Misafir)
            .Include(f => f.Rezervasyon).ThenInclude(r => r.Oda);

        if (!string.IsNullOrWhiteSpace(arama))
        {
            var desen = $"%{arama.Trim()}%";
            q = q.Where(f => EF.Functions.ILike(f.FaturaNo, desen)
                             || EF.Functions.ILike(f.Rezervasyon.RezervasyonNo, desen)
                             || EF.Functions.ILike(f.Rezervasyon.Misafir.Ad + " " + f.Rezervasyon.Misafir.Soyad, desen));
        }

        return await q.OrderByDescending(f => f.KesimTarihi).Take(200).ToListAsync();
    }

    public async Task<Fatura> FaturaDetayAsync(int faturaId)
    {
        await using var db = new OtelDbContext();
        return await db.Faturalar.AsNoTracking()
            .Include(f => f.Rezervasyon).ThenInclude(r => r.Misafir)
            .Include(f => f.Rezervasyon).ThenInclude(r => r.Oda).ThenInclude(o => o.OdaTipi)
            .Include(f => f.Rezervasyon).ThenInclude(r => r.Ekstralar).ThenInclude(e => e.EkstraHizmet)
            .Include(f => f.Rezervasyon).ThenInclude(r => r.Odemeler)
            .AsSplitQuery()
            .FirstAsync(f => f.Id == faturaId);
    }
}
