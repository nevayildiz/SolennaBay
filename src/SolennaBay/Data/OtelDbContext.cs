using Microsoft.EntityFrameworkCore;
using SolennaBay.Models;

namespace SolennaBay.Data;

/// <summary>
/// Entity Framework Core ile PostgreSQL bağlantısı.
/// Tablolar database/01_sema.sql ile oluşturulur; buradaki eşleme o şemayla birebir uyumludur.
/// Masaüstü uygulamada her işlem için kısa ömürlü bir context açılır:
///     await using var db = new OtelDbContext();
/// </summary>
public class OtelDbContext : DbContext
{
    public DbSet<Kullanici> Kullanicilar => Set<Kullanici>();
    public DbSet<Personel> Personel => Set<Personel>();
    public DbSet<Misafir> Misafirler => Set<Misafir>();
    public DbSet<OdaTipi> OdaTipleri => Set<OdaTipi>();
    public DbSet<Oda> Odalar => Set<Oda>();
    public DbSet<SezonFiyati> SezonFiyatlari => Set<SezonFiyati>();
    public DbSet<Rezervasyon> Rezervasyonlar => Set<Rezervasyon>();
    public DbSet<EkstraHizmet> EkstraHizmetler => Set<EkstraHizmet>();
    public DbSet<RezervasyonEkstrasi> RezervasyonEkstralari => Set<RezervasyonEkstrasi>();
    public DbSet<Odeme> Odemeler => Set<Odeme>();
    public DbSet<Fatura> Faturalar => Set<Fatura>();
    public DbSet<IslemKaydi> IslemGecmisi => Set<IslemKaydi>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        if (!options.IsConfigured)
        {
            options.UseNpgsql(Ayarlar.BaglantiCumlesi)
                   .UseSnakeCaseNamingConvention(); // GirisTarihi ↔ giris_tarihi
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // Tüm enum'lar veritabanında metin olarak saklanır ('Konakliyor', 'Deniz' ...)
        builder.Properties<KullaniciRolu>().HaveConversion<string>();
        builder.Properties<OdaDurumu>().HaveConversion<string>();
        builder.Properties<Manzara>().HaveConversion<string>();
        builder.Properties<RezervasyonDurumu>().HaveConversion<string>();
        builder.Properties<RezervasyonKanali>().HaveConversion<string>();
        builder.Properties<EkstraKategori>().HaveConversion<string>();
        builder.Properties<OdemeYontemi>().HaveConversion<string>();
        builder.Properties<IslemTuru>().HaveConversion<string>();
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Kullanici>().ToTable("kullanicilar");

        model.Entity<Personel>(e =>
        {
            e.ToTable("personel");
            e.HasOne(p => p.Kullanici).WithOne().HasForeignKey<Personel>(p => p.KullaniciId);
        });

        model.Entity<Misafir>(e =>
        {
            e.ToTable("misafirler");
            e.HasOne(m => m.Kullanici).WithOne().HasForeignKey<Misafir>(m => m.KullaniciId);
        });

        // Kalıtım: tek tablo, "kategori" sütunu alt sınıfı belirler
        model.Entity<OdaTipi>(e =>
        {
            e.ToTable("oda_tipleri");
            e.HasDiscriminator<string>("Kategori")
             .HasValue<StandartOda>("Standart")
             .HasValue<DeluxeOda>("Deluxe")
             .HasValue<SuitOda>("Suit")
             .HasValue<AileOdasi>("Aile");
        });

        model.Entity<Oda>(e =>
        {
            e.ToTable("odalar");
            e.HasOne(o => o.OdaTipi).WithMany(t => t.Odalar).HasForeignKey(o => o.OdaTipiId);
        });

        model.Entity<SezonFiyati>().ToTable("sezon_fiyatlari");

        model.Entity<Rezervasyon>(e =>
        {
            e.ToTable("rezervasyonlar");
            e.Property(r => r.RezervasyonNo).HasDefaultValueSql(
                "'SB-' || to_char(now(), 'YYYY') || '-' || lpad(nextval('rezervasyon_no_seq')::text, 5, '0')");
            e.HasOne(r => r.Misafir).WithMany(m => m.Rezervasyonlar).HasForeignKey(r => r.MisafirId);
            e.HasOne(r => r.Oda).WithMany(o => o.Rezervasyonlar).HasForeignKey(r => r.OdaId);
            e.HasOne(r => r.Fatura).WithOne(f => f.Rezervasyon).HasForeignKey<Fatura>(f => f.RezervasyonId);
        });

        model.Entity<EkstraHizmet>().ToTable("ekstra_hizmetler");

        model.Entity<RezervasyonEkstrasi>(e =>
        {
            e.ToTable("rezervasyon_ekstralari");
            e.HasOne(x => x.Rezervasyon).WithMany(r => r.Ekstralar).HasForeignKey(x => x.RezervasyonId);
        });

        model.Entity<Odeme>(e =>
        {
            e.ToTable("odemeler");
            e.HasOne(o => o.Rezervasyon).WithMany(r => r.Odemeler).HasForeignKey(o => o.RezervasyonId);
        });

        model.Entity<IslemKaydi>(e =>
        {
            e.ToTable("islem_gecmisi");
            e.HasOne(i => i.Kullanici).WithMany().HasForeignKey(i => i.KullaniciId);
            e.HasOne(i => i.Rezervasyon).WithMany().HasForeignKey(i => i.RezervasyonId);
        });

        model.Entity<Fatura>(e =>
        {
            e.ToTable("faturalar");
            e.Property(f => f.FaturaNo).HasDefaultValueSql(
                "'FT-' || to_char(now(), 'YYYY') || '-' || lpad(nextval('fatura_no_seq')::text, 6, '0')");
        });
    }
}
