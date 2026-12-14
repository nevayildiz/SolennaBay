using System.Diagnostics;
using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SolennaBay.Models;

namespace SolennaBay.Services;

/// <summary>
/// Kesilen faturayı A4 PDF olarak "Belgeler/Solenna Bay Faturalar" klasörüne kaydeder ve açar.
/// QuestPDF kütüphanesi kullanılır (bireysel / eğitim kullanımı için ücretsiz Community lisansı).
/// </summary>
public static class FaturaPdfServisi
{
    private static CultureInfo Tr => Dil.Kultur;

    private const string Espresso = "#2E2420";
    private const string Terrakota = "#A94F2C";
    private const string Krem = "#FAF6F0";
    private const string Kenar = "#EDE4D8";
    private const string Soluk = "#6E625A";

    public static string Klasor =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Solenna Bay Faturalar");

    /// <returns>Kaydedilen dosyanın tam yolu</returns>
    public static async Task<string> KaydetVeAcAsync(int faturaId)
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var fatura = await new RezervasyonServisi().FaturaDetayAsync(faturaId);

        Directory.CreateDirectory(Klasor);
        var yol = Path.Combine(Klasor, $"{fatura.FaturaNo}.pdf");

        await Task.Run(() => BelgeOlustur(fatura).GeneratePdf(yol));

        // macOS'ta varsayılan PDF görüntüleyicide (Önizleme) açar
        Process.Start(new ProcessStartInfo(yol) { UseShellExecute = true });
        return yol;
    }

    private static Document BelgeOlustur(Fatura f) =>
        Document.Create(belge => belge.Page(sayfa =>
        {
            sayfa.Size(PageSizes.A4);
            sayfa.Margin(40);
            sayfa.PageColor(Colors.White);
            sayfa.DefaultTextStyle(t => t.FontSize(10).FontColor(Espresso));

            sayfa.Header().Element(c => UstBilgi(c, f));
            sayfa.Content().PaddingVertical(20).Element(c => Icerik(c, f));
            sayfa.Footer().Element(AltBilgi);
        }));

    private static void UstBilgi(IContainer c, Fatura f)
    {
        c.Column(sutun =>
        {
            sutun.Item().Row(satir =>
            {
                satir.RelativeItem().Column(sol =>
                {
                    sol.Item().Text("Solenna Bay").FontSize(26).Bold().FontColor(Terrakota);
                    sol.Item().Text("HOTEL & SPA · BODRUM").FontSize(8).FontColor(Soluk);
                    sol.Item().PaddingTop(8).Text("Gümbet Mah. Sahil Cad. No: 12, 48400 Bodrum / Muğla").FontSize(8).FontColor(Soluk);
                    sol.Item().Text("info@solennabay.com · solennabay.com").FontSize(8).FontColor(Soluk);
                });

                satir.ConstantItem(210).Column(sag =>
                {
                    sag.Item().AlignRight().Text(Dil.T("FATURA")).FontSize(22).Bold();
                    sag.Item().AlignRight().Text($"No: {f.FaturaNo}");
                    sag.Item().AlignRight().Text(Dil.F("Tarih: {0:dd.MM.yyyy HH:mm}", f.KesimTarihi.ToLocalTime()));
                    sag.Item().AlignRight().Text(Dil.F("Rezervasyon: {0}", f.Rezervasyon.RezervasyonNo));
                });
            });
            sutun.Item().PaddingTop(14).LineHorizontal(1.5f).LineColor(Terrakota);
        });
    }

    private static void Icerik(IContainer c, Fatura f)
    {
        var r = f.Rezervasyon;
        var m = r.Misafir;

        c.Column(sutun =>
        {
            sutun.Spacing(18);

            // Misafir ve konaklama bilgileri
            sutun.Item().Row(satir =>
            {
                satir.RelativeItem().Element(Kutu).Column(k =>
                {
                    k.Item().Text(Dil.T("MİSAFİR")).FontSize(8).Bold().FontColor(Soluk);
                    k.Item().PaddingTop(4).Text(m.AdSoyad).FontSize(12).Bold();
                    k.Item().Text(m.TcKimlikNo is not null ? $"T.C. {Maskele(m.TcKimlikNo)}" : Dil.F("Pasaport {0} · {1}", m.PasaportNo, m.Uyruk));
                    if (!string.IsNullOrEmpty(m.Telefon)) k.Item().Text(m.Telefon);
                    if (!string.IsNullOrEmpty(m.Eposta)) k.Item().Text(m.Eposta);
                });

                satir.ConstantItem(16);

                satir.RelativeItem().Element(Kutu).Column(k =>
                {
                    k.Item().Text(Dil.T("KONAKLAMA")).FontSize(8).Bold().FontColor(Soluk);
                    k.Item().PaddingTop(4).Text(Dil.F("Oda {0} · {1}", r.Oda.OdaNo, Dil.T(r.Oda.OdaTipi.Ad))).FontSize(12).Bold();
                    k.Item().Text(Dil.F("Giriş: {0}", r.GirisTarihi.ToString("d MMMM yyyy", Tr)));
                    k.Item().Text(Dil.F("Çıkış: {0}", r.CikisTarihi.ToString("d MMMM yyyy", Tr)));
                    k.Item().Text(Dil.Sayi(r.GeceSayisi, "{0} gece", "{0} night") + " · " + Dil.F("{0} yetişkin", r.Yetiskin) +
                        (r.Cocuk > 0 ? ", " + Dil.F("{0} çocuk", r.Cocuk) : ""));
                });
            });

            // Kalemler
            sutun.Item().Table(tablo =>
            {
                tablo.ColumnsDefinition(s =>
                {
                    s.RelativeColumn(5);
                    s.RelativeColumn(1);
                    s.RelativeColumn(2);
                    s.RelativeColumn(2);
                });

                tablo.Header(b =>
                {
                    b.Cell().Element(BaslikHucresi).Text(Dil.T("Açıklama"));
                    b.Cell().Element(BaslikHucresi).AlignRight().Text(Dil.T("Adet"));
                    b.Cell().Element(BaslikHucresi).AlignRight().Text(Dil.T("Birim Fiyat"));
                    b.Cell().Element(BaslikHucresi).AlignRight().Text(Dil.T("Tutar"));
                });

                tablo.Cell().Element(Hucre).Text(Dil.F("Konaklama · {0}", Dil.T(r.Oda.OdaTipi.Ad)));
                tablo.Cell().Element(Hucre).AlignRight().Text(Dil.Sayi(r.GeceSayisi, "{0} gece", "{0} night"));
                tablo.Cell().Element(Hucre).AlignRight().Text(TL(r.GecelikFiyat));
                tablo.Cell().Element(Hucre).AlignRight().Text(TL(r.ToplamTutar));

                foreach (var e in r.Ekstralar.OrderBy(x => x.Tarih))
                {
                    tablo.Cell().Element(Hucre).Text($"{Dil.T(e.EkstraHizmet.Ad)} ({e.Tarih.ToLocalTime():dd.MM})");
                    tablo.Cell().Element(Hucre).AlignRight().Text(e.Adet.ToString());
                    tablo.Cell().Element(Hucre).AlignRight().Text(TL(e.BirimFiyat));
                    tablo.Cell().Element(Hucre).AlignRight().Text(TL(e.Tutar));
                }
            });

            // Toplamlar
            sutun.Item().AlignRight().Width(250).Column(t =>
            {
                ToplamSatiri(t, Dil.T("Ara toplam"), TL(f.AraToplam), false);
                ToplamSatiri(t, Dil.F("KDV ({0})", Dil.Yuzde((f.KdvOrani * 100).ToString("0"))), TL(f.Kdv), false);
                t.Item().PaddingVertical(4).LineHorizontal(1).LineColor(Kenar);
                ToplamSatiri(t, Dil.T("GENEL TOPLAM"), TL(f.Toplam), true);
            });

            // Ödemeler
            sutun.Item().Column(o =>
            {
                o.Item().Text(Dil.T("ÖDEMELER")).FontSize(8).Bold().FontColor(Soluk);
                foreach (var odeme in r.Odemeler.OrderBy(x => x.Tarih))
                {
                    o.Item().PaddingTop(4).Row(s =>
                    {
                        s.RelativeItem().Text($"{odeme.Tarih.ToLocalTime():dd.MM.yyyy} · {OdemeAdi(odeme.Yontem)}");
                        s.ConstantItem(120).AlignRight().Text(TL(odeme.Tutar));
                    });
                }

                var kalan = f.Toplam - r.Odemeler.Sum(x => x.Tutar);
                o.Item().PaddingTop(6).Row(s =>
                {
                    s.RelativeItem().Text(Dil.T("Kalan bakiye")).Bold();
                    s.ConstantItem(120).AlignRight().Text(TL(Math.Max(0, kalan))).Bold();
                });
            });
        });
    }

    private static void AltBilgi(IContainer c)
    {
        c.Column(s =>
        {
            s.Item().LineHorizontal(0.5f).LineColor(Kenar);
            s.Item().PaddingTop(6).Row(r =>
            {
                r.RelativeItem().Text(Dil.T("Bizi tercih ettiğiniz için teşekkür ederiz. Yine bekleriz!")).FontSize(8).FontColor(Soluk);
                r.ConstantItem(80).AlignRight().Text(t =>
                {
                    t.Span(Dil.T("Sayfa ")).FontSize(8).FontColor(Soluk);
                    t.CurrentPageNumber().FontSize(8).FontColor(Soluk);
                    t.Span(" / ").FontSize(8).FontColor(Soluk);
                    t.TotalPages().FontSize(8).FontColor(Soluk);
                });
            });
            s.Item().PaddingTop(2)
             .Text(Dil.T("Bu belge Solenna Bay otel otomasyonu (NTP dönem projesi) tarafından üretilmiş örnek bir faturadır; mali değeri yoktur."))
             .FontSize(7).FontColor(Soluk);
        });
    }

    // ------------------------------------------------------------------ yardımcılar

    private static IContainer Kutu(IContainer c) => c.Background(Krem).Padding(12);

    private static IContainer BaslikHucresi(IContainer c) =>
        c.Background(Espresso).PaddingVertical(6).PaddingHorizontal(8)
         .DefaultTextStyle(t => t.FontColor(Colors.White).Bold().FontSize(9));

    private static IContainer Hucre(IContainer c) =>
        c.BorderBottom(1).BorderColor(Kenar).PaddingVertical(7).PaddingHorizontal(8);

    private static void ToplamSatiri(ColumnDescriptor c, string etiket, string deger, bool vurgulu)
    {
        c.Item().PaddingVertical(2).Row(r =>
        {
            var e = r.RelativeItem().Text(etiket);
            var d = r.ConstantItem(120).AlignRight().Text(deger);
            if (vurgulu)
            {
                e.Bold().FontSize(12);
                d.Bold().FontSize(12).FontColor(Terrakota);
            }
        });
    }

    private static string TL(decimal tutar) => tutar.ToString("C2", Tr);

    private static string Maskele(string tc) => tc.Length == 11 ? $"{tc[..3]}*****{tc[^3..]}" : tc;

    private static string OdemeAdi(OdemeYontemi y) => y switch
    {
        OdemeYontemi.Nakit => Dil.T("Nakit"),
        OdemeYontemi.Kart => Dil.T("Kredi kartı"),
        OdemeYontemi.Havale => Dil.T("Havale / EFT"),
        OdemeYontemi.Online => Dil.T("Online ödeme"),
        _ => y.ToString()
    };
}
