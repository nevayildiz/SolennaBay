using System.Diagnostics;
using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace SolennaBay.Services;

/// <summary>
/// Yönetim raporunu A4 PDF olarak "Belgeler/Solenna Bay Raporlar" klasörüne kaydeder ve açar.
/// Ekrandaki raporla aynı veriyi kullanır (veritabanına yeniden gitmez).
/// </summary>
public static class RaporPdfServisi
{
    private static readonly CultureInfo Tr = new("tr-TR");

    private const string Espresso = "#2E2420";
    private const string Terrakota = "#A94F2C";
    private const string Krem = "#FAF6F0";
    private const string Kenar = "#EDE4D8";
    private const string Soluk = "#6E625A";

    public static string Klasor =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Solenna Bay Raporlar");

    public static async Task<string> KaydetVeAcAsync(DonemRaporu r, RaporDonemi donem, TahminSonucu? tahmin)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        Directory.CreateDirectory(Klasor);
        var yol = Path.Combine(Klasor, $"Rapor_{donem}_{DateTime.Now:yyyy-MM-dd_HHmm}.pdf");
        var hazirlayan = Oturum.Kisi?.AdSoyad ?? "—";

        await Task.Run(() => Belge(r, donem, tahmin, hazirlayan).GeneratePdf(yol));
        Process.Start(new ProcessStartInfo(yol) { UseShellExecute = true });
        return yol;
    }

    private static string DonemAdi(RaporDonemi d) => d switch
    {
        RaporDonemi.GecenAy => "Geçen Ay",
        RaporDonemi.Son3Ay => "Son 3 Ay",
        RaporDonemi.BuYil => "Bu Yıl",
        RaporDonemi.Son12Ay => "Son 12 Ay",
        _ => "Bu Ay"
    };

    private static Document Belge(DonemRaporu r, RaporDonemi donem, TahminSonucu? tahmin, string hazirlayan) =>
        Document.Create(belge => belge.Page(sayfa =>
        {
            sayfa.Size(PageSizes.A4);
            sayfa.Margin(36);
            sayfa.PageColor(Colors.White);
            sayfa.DefaultTextStyle(t => t.FontSize(9.5f).FontColor(Espresso));

            sayfa.Header().Column(c =>
            {
                c.Item().Row(satir =>
                {
                    satir.RelativeItem().Column(sol =>
                    {
                        sol.Item().Text("Solenna Bay").FontSize(22).Bold().FontColor(Terrakota);
                        sol.Item().Text("HOTEL & SPA · BODRUM").FontSize(8).FontColor(Soluk);
                    });
                    satir.ConstantItem(240).Column(sag =>
                    {
                        sag.Item().AlignRight().Text("YÖNETİM RAPORU").FontSize(16).Bold();
                        sag.Item().AlignRight().Text($"{DonemAdi(donem)} · {r.Baslangic:dd.MM.yyyy} – {r.Bitis.AddDays(-1):dd.MM.yyyy}");
                        sag.Item().AlignRight().Text($"Hazırlayan: {hazirlayan} · {DateTime.Now:dd.MM.yyyy HH:mm}").FontSize(8).FontColor(Soluk);
                    });
                });
                c.Item().PaddingTop(10).LineHorizontal(1.5f).LineColor(Terrakota);
            });

            sayfa.Content().PaddingVertical(14).Column(c =>
            {
                c.Spacing(14);

                // Göstergeler
                c.Item().Element(Baslik).Text("Temel göstergeler");
                c.Item().Table(t =>
                {
                    t.ColumnsDefinition(cd => { cd.RelativeColumn(2); cd.RelativeColumn(); cd.RelativeColumn(); cd.RelativeColumn(); });
                    t.Header(h =>
                    {
                        h.Cell().Element(BaslikHucresi).Text("Gösterge");
                        h.Cell().Element(BaslikHucresi).AlignRight().Text("Bu dönem");
                        h.Cell().Element(BaslikHucresi).AlignRight().Text("Geçen yıl");
                        h.Cell().Element(BaslikHucresi).AlignRight().Text("Değişim");
                    });
                    var o = r.Ozet;
                    var g = r.GecenYil;
                    Satir(t, "Toplam gelir", TL(o.ToplamGelir), g is null ? "—" : TL(g.ToplamGelir), Yuzde(o.ToplamGelir, g?.ToplamGelir));
                    Satir(t, "Oda geliri", TL(o.OdaGeliri), g is null ? "—" : TL(g.OdaGeliri), Yuzde(o.OdaGeliri, g?.OdaGeliri));
                    Satir(t, "Ekstra hizmet geliri", TL(o.EkstraGeliri), g is null ? "—" : TL(g.EkstraGeliri), Yuzde(o.EkstraGeliri, g?.EkstraGeliri));
                    Satir(t, "Doluluk", $"%{Math.Round(o.Doluluk * 100)}", g is null ? "—" : $"%{Math.Round(g.Doluluk * 100)}",
                        g is null ? "—" : $"{Math.Round((o.Doluluk - g.Doluluk) * 100):+0;-0;0} puan");
                    Satir(t, "Satılan oda-gece", o.SatilanGece.ToString("N0", Tr), g is null ? "—" : g.SatilanGece.ToString("N0", Tr),
                        Yuzde(o.SatilanGece, g?.SatilanGece));
                    Satir(t, "ADR (ort. gecelik fiyat)", TL(o.Adr), g is null ? "—" : TL(g.Adr), Yuzde(o.Adr, g?.Adr));
                    Satir(t, "RevPAR", TL(o.RevPar), g is null ? "—" : TL(g.RevPar), Yuzde(o.RevPar, g?.RevPar));
                });

                c.Item().Background(Krem).Padding(10).Text(txt =>
                {
                    txt.Span("Dönemde girişi olan rezervasyon: ").FontColor(Soluk);
                    txt.Span($"{r.RezervasyonSayisi:N0}").Bold();
                    txt.Span("   ·   İptal oranı: ").FontColor(Soluk);
                    txt.Span(r.RezervasyonSayisi > 0 ? $"%{Math.Round(100.0 * r.IptalSayisi / r.RezervasyonSayisi, 1)}" : "—").Bold();
                    txt.Span("   ·   Online pay: ").FontColor(Soluk);
                    txt.Span($"%{Math.Round(r.OnlineOran * 100)}").Bold();
                    txt.Span("   ·   Ortalama konaklama: ").FontColor(Soluk);
                    txt.Span($"{r.OrtalamaGece:0.0} gece").Bold();
                });

                // Kırılımlar (iki sütun)
                c.Item().Row(satir =>
                {
                    satir.Spacing(16);
                    satir.RelativeItem().Column(k => Kirilim(k, "Oda tipine göre oda geliri", r.OdaTipleri, para: true));
                    satir.RelativeItem().Column(k => Kirilim(k, "Satış kanalı", r.Kanallar, para: true));
                });
                c.Item().Row(satir =>
                {
                    satir.Spacing(16);
                    satir.RelativeItem().Column(k => Kirilim(k, "Ekstra hizmetler", r.Ekstralar, para: true));
                    satir.RelativeItem().Column(k => Kirilim(k, "Misafir uyruğu", r.Uyruklar, para: false));
                });

                // Son 12 ay
                c.Item().Element(Baslik).Text("Son 12 ay");
                c.Item().Table(t =>
                {
                    t.ColumnsDefinition(cd => { cd.RelativeColumn(2); cd.RelativeColumn(2); cd.RelativeColumn(); });
                    t.Header(h =>
                    {
                        h.Cell().Element(BaslikHucresi).Text("Ay");
                        h.Cell().Element(BaslikHucresi).AlignRight().Text("Toplam gelir");
                        h.Cell().Element(BaslikHucresi).AlignRight().Text("Doluluk");
                    });
                    foreach (var a in r.SonOnIkiAy)
                    {
                        t.Cell().Element(Hucre).Text(a.Ay.ToString("MMMM yyyy", Tr) + (a.Suruyor ? " (devam ediyor)" : ""));
                        t.Cell().Element(Hucre).AlignRight().Text(TL(a.Gelir));
                        t.Cell().Element(Hucre).AlignRight().Text($"%{Math.Round(a.Doluluk * 100)}");
                    }
                });

                // Tahmin
                if (tahmin is not null && tahmin.Gunler.Count > 0)
                {
                    var ort = tahmin.Gunler.Average(g => g.TahminOran);
                    var zirve = tahmin.Gunler.MaxBy(g => g.TahminOran)!;
                    var kesin = tahmin.Gunler.Average(g => g.RezerveOran);
                    c.Item().Element(Baslik).Text("Önümüzdeki 30 gün · ML.NET doluluk tahmini");
                    c.Item().Background(Krem).Padding(10).Column(k =>
                    {
                        k.Item().Text($"Beklenen ortalama doluluk: %{Math.Round(ort * 100)}   (bugün itibarıyla kesin rezervasyon: %{Math.Round(kesin * 100)})");
                        k.Item().Text($"En yoğun gün: {zirve.Tarih.ToString("d MMMM dddd", Tr)} · %{Math.Round(zirve.TahminOran * 100)}");
                        k.Item().PaddingTop(4).Text($"Model: SDCA regresyon, {tahmin.EgitimOrnekSayisi:N0} örnek, geçmiş ortalama hata ±%{tahmin.OrtalamaHataYuzde:0.0}")
                            .FontSize(8).FontColor(Soluk);
                    });
                }
            });

            sayfa.Footer().AlignCenter().Text(t =>
            {
                t.Span("Solenna Bay Hotel & Spa · Gizli — yalnızca şirket içi kullanım · Sayfa ").FontSize(8).FontColor(Soluk);
                t.CurrentPageNumber().FontSize(8).FontColor(Soluk);
            });
        }));

    private static void Kirilim(ColumnDescriptor c, string baslik, List<KirilimSatiri> satirlar, bool para)
    {
        c.Item().Element(Baslik).Text(baslik);
        if (satirlar.Count == 0)
        {
            c.Item().PaddingTop(4).Text("Bu dönemde kayıt yok.").FontColor(Soluk);
            return;
        }
        c.Item().Table(t =>
        {
            t.ColumnsDefinition(cd => { cd.RelativeColumn(3); cd.RelativeColumn(2); cd.ConstantColumn(40); });
            foreach (var s in satirlar)
            {
                t.Cell().Element(Hucre).Column(h =>
                {
                    h.Item().Text(s.Ad);
                    h.Item().Text(s.Ek).FontSize(7.5f).FontColor(Soluk);
                });
                t.Cell().Element(Hucre).AlignRight().AlignMiddle().Text(para ? TL(s.Deger) : s.Deger.ToString("N0", Tr));
                t.Cell().Element(Hucre).AlignRight().AlignMiddle().Text($"%{Math.Round(s.Oran * 100)}").FontColor(Soluk);
            }
        });
    }

    private static void Satir(TableDescriptor t, string ad, string simdi, string once, string degisim)
    {
        t.Cell().Element(Hucre).Text(ad);
        t.Cell().Element(Hucre).AlignRight().Text(simdi).SemiBold();
        t.Cell().Element(Hucre).AlignRight().Text(once).FontColor(Soluk);
        t.Cell().Element(Hucre).AlignRight().Text(degisim);
    }

    private static string Yuzde(decimal simdi, decimal? once) =>
        once is null or 0 ? "—" : $"{Math.Round((simdi - once.Value) / once.Value * 100, 1):+0.0;-0.0;0}%";

    private static IContainer Baslik(IContainer c) =>
        c.PaddingBottom(4).DefaultTextStyle(t => t.FontSize(11).Bold().FontColor(Terrakota));

    private static IContainer BaslikHucresi(IContainer c) =>
        c.Background(Espresso).PaddingVertical(5).PaddingHorizontal(8)
         .DefaultTextStyle(t => t.FontColor(Colors.White).Bold().FontSize(8.5f));

    private static IContainer Hucre(IContainer c) =>
        c.BorderBottom(1).BorderColor(Kenar).PaddingVertical(5).PaddingHorizontal(8);

    private static string TL(decimal tutar) => tutar.ToString("C0", Tr);
}
