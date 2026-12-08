namespace SolennaBay.Models;

public class Rezervasyon
{
    public int Id { get; set; }

    /// <summary>Veritabanı otomatik üretir (SB-2026-01234). Yeni kayıtta boş bırakılır.</summary>
    public string RezervasyonNo { get; set; } = null!;

    public int MisafirId { get; set; }
    public Misafir Misafir { get; set; } = null!;
    public int OdaId { get; set; }
    public Oda Oda { get; set; } = null!;

    public DateOnly GirisTarihi { get; set; }
    public DateOnly CikisTarihi { get; set; }
    public short Yetiskin { get; set; } = 1;
    public short Cocuk { get; set; }

    public RezervasyonDurumu Durum { get; set; } = RezervasyonDurumu.Onayli;
    public RezervasyonKanali Kanal { get; set; } = RezervasyonKanali.Resepsiyon;

    /// <summary>Rezervasyon anındaki gecelik fiyat; sonradan oda fiyatı değişse de bu değişmez.</summary>
    public decimal GecelikFiyat { get; set; }
    public decimal ToplamTutar { get; set; }

    public int? OlusturanKullaniciId { get; set; }
    public DateTime OlusturmaTarihi { get; set; } = DateTime.UtcNow;
    public string? Notlar { get; set; }

    public ICollection<RezervasyonEkstrasi> Ekstralar { get; set; } = new List<RezervasyonEkstrasi>();
    public ICollection<Odeme> Odemeler { get; set; } = new List<Odeme>();
    public Fatura? Fatura { get; set; }

    public int GeceSayisi => CikisTarihi.DayNumber - GirisTarihi.DayNumber;

    public decimal EkstraToplami => Ekstralar.Sum(e => e.Tutar);

    public decimal OdenenTutar => Odemeler.Sum(o => o.Tutar);

    public string DurumAdi => Durum switch
    {
        RezervasyonDurumu.Opsiyonlu => "Opsiyonlu",
        RezervasyonDurumu.Onayli => "Onaylı",
        RezervasyonDurumu.Konakliyor => "Konaklıyor",
        RezervasyonDurumu.Tamamlandi => "Tamamlandı",
        RezervasyonDurumu.Iptal => "İptal",
        _ => Durum.ToString()
    };

    /// <summary>İki tarih aralığı çakışıyor mu? ([giriş, çıkış) — çıkış günü yeni misafir girebilir.)</summary>
    public bool CakisiyorMu(DateOnly giris, DateOnly cikis) =>
        Durum != RezervasyonDurumu.Iptal && giris < CikisTarihi && GirisTarihi < cikis;
}
