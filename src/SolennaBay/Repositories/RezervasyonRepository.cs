using Microsoft.EntityFrameworkCore;
using SolennaBay.Data;
using SolennaBay.Models;

namespace SolennaBay.Repositories;

/// <summary>Rezervasyonlara özel sorgular. Genel işlemleri Repository&lt;T&gt;'den miras alır.</summary>
public class RezervasyonRepository : Repository<Rezervasyon>
{
    public RezervasyonRepository(OtelDbContext db) : base(db) { }

    /// <summary>Verilen tarih aralığıyla kesişen (iptal edilmemiş) rezervasyonlar.</summary>
    public Task<List<Rezervasyon>> AraliktakileriGetirAsync(DateOnly baslangic, DateOnly bitis) =>
        Tablo.AsNoTracking()
             .Where(r => r.Durum != RezervasyonDurumu.Iptal && r.GirisTarihi < bitis && r.CikisTarihi > baslangic)
             .ToListAsync();

    /// <summary>Belirli günde giriş yapacak misafirler (misafir ve oda bilgisiyle).</summary>
    public Task<List<Rezervasyon>> GunlukGirisleriGetirAsync(DateOnly gun) =>
        Tablo.AsNoTracking()
             .Include(r => r.Misafir)
             .Include(r => r.Oda).ThenInclude(o => o.OdaTipi)
             .Where(r => r.GirisTarihi == gun && r.Durum != RezervasyonDurumu.Iptal)
             .OrderBy(r => r.Oda.OdaNo)
             .ToListAsync();

    /// <summary>Oda, verilen tarihlerde boş mu? (Veritabanındaki EXCLUDE kısıtının uygulama tarafındaki karşılığı.)</summary>
    public async Task<bool> OdaMusaitMiAsync(int odaId, DateOnly giris, DateOnly cikis, int? haricRezervasyonId = null) =>
        !await Tablo.AnyAsync(r => r.OdaId == odaId
                                   && r.Id != haricRezervasyonId
                                   && r.Durum != RezervasyonDurumu.Iptal
                                   && r.GirisTarihi < cikis && r.CikisTarihi > giris);

    /// <summary>Misafirin bugünden sonraki ilk rezervasyonu.</summary>
    public Task<Rezervasyon?> YaklasanRezervasyonAsync(int misafirId) =>
        Tablo.AsNoTracking()
             .Include(r => r.Oda).ThenInclude(o => o.OdaTipi)
             .Include(r => r.Odemeler)
             .Where(r => r.MisafirId == misafirId
                         && r.CikisTarihi >= DateOnly.FromDateTime(DateTime.Today)
                         && r.Durum != RezervasyonDurumu.Iptal)
             .OrderBy(r => r.GirisTarihi)
             .FirstOrDefaultAsync();
}
