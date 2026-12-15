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
    private static CultureInfo Tr => Dil.Kultur;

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
        RaporDonemi.GecenAy => Dil.T("Geçen Ay"),
        RaporDonemi.Son3Ay => Dil.T("Son 3 Ay"),
        RaporDonemi.BuYil => Dil.T("Bu Yıl"),
        RaporDonemi.Son12Ay => Dil.T("Son 12 Ay"),
        _ => Dil.T("Bu Ay")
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
                        sag.Item().AlignRight().Text(Dil.T("YÖNETİM RAPORU")).FontSize(16).Bold();
                        sag.Item().AlignRight().Text($"{DonemAdi(donem)} · {r.Baslangic:dd.MM.yyyy} – {r.Bitis.AddDays(-1):dd.MM.yyyy}");
                        sag.Item().AlignRight().Text(Dil.F("Hazırlayan: {0} · {1:dd.MM.yyyy HH:mm}", hazirlayan, DateTime.Now)).FontSize(8).FontColor(Soluk);
                    });
                });
                c.Item().PaddingTop(10).LineHorizontal(1.5f).LineColor(Terrakota);
            });

            sayfa.Content().PaddingVertical(14).Column(c =>
            {
                c.Spacing(14);

                // Göstergeler
                c.Item().Element(Baslik).Text(Dil.T("Temel göstergeler"));
                c.Item().Table(t =>
                {
                    t.ColumnsDefinition(cd => { cd.RelativeColumn(2); cd.RelativeColumn(); cd.RelativeColumn(); cd.RelativeColumn(); });
                    t.Header(h =>
                    {
                        h.Cell().Element(BaslikHucresi).Text(Dil.T("Gösterge"));
                        h.Cell().Element(BaslikHucresi).AlignRight().Text(Dil.T("Bu dönem"));
                        h.Cell().Element(BaslikHucresi).AlignRight().Text(Dil.T("Geçen yıl"));
                        h.Cell().Element(BaslikHucresi).AlignRight().Text(Dil.T("Değişim"));
                    });
                    var o = r.Ozet;
                    var g = r.GecenYil;
                    Satir(t, Dil.T("Toplam gelir"), TL(o.ToplamGelir), g is null ? "—" : TL(g.ToplamGelir), Yuzde(o.ToplamGelir, g?.ToplamGelir));
                    Satir(t, Dil.T("Oda geliri"), TL(o.OdaGeliri), g is null ? "—" : TL(g.OdaGeliri), Yuzde(o.OdaGeliri, g?.OdaGeliri));
                    Satir(t, Dil.T("Ekstra hizmet geliri"), TL(o.EkstraGeliri), g is null ? "—" : TL(g.EkstraGeliri), Yuzde(o.EkstraGeliri, g?.EkstraGeliri));
                    Satir(t, Dil.T("Doluluk"), Dil.Yuzde(Math.Round(o.Doluluk * 100)), g is null ? "—" : Dil.Yuzde(Math.Round(g.Doluluk * 100)),
                        g is null ? "—" : Dil.F("{0:+0;-0;0} puan", Math.Round((o.Doluluk - g.Doluluk) * 100)));
                    Satir(t, Dil.T("Satılan oda-gece"), o.SatilanGece.ToString("N0", Tr), g is null ? "—" : g.SatilanGece.ToString("N0", Tr),
                        Yuzde(o.SatilanGece, g?.SatilanGece));
                    Satir(t, Dil.T("ADR (ort. gecelik fiyat)"), TL(o.Adr), g is null ? "—" : TL(g.Adr), Yuzde(o.Adr, g?.Adr));
                    Satir(t, Dil.T("RevPAR"), TL(o.RevPar), g is null ? "—" : TL(g.RevPar), Yuzde(o.RevPar, g?.RevPar));
                });

                c.Item().Background(Krem).Padding(10).Text(txt =>
                {
                    txt.Span(Dil.T("Dönemde girişi olan rezervasyon: ")).FontColor(Soluk);
                    txt.Span($"{r.RezervasyonSayisi:N0}").Bold();
                    txt.Span(Dil.T("   ·   İptal oranı: ")).FontColor(Soluk);
                    txt.Span(r.RezervasyonSayisi > 0 ? Dil.Yuzde(Math.Round(100.0 * r.IptalSayisi / r.RezervasyonSayisi, 1)) : "—").Bold();
                    txt.Span(Dil.T("   ·   Online pay: ")).FontColor(Soluk);
                    txt.Span(Dil.Yuzde(Math.Round(r.OnlineOran * 100))).Bold();
                    txt.Span(Dil.T("   ·   Ortalama konaklama: ")).FontColor(Soluk);
                    txt.Span(Dil.F("{0:0.0} gece", r.OrtalamaGece)).Bold();
                });

                // Kırılımlar (iki sütun)
                c.Item().Row(satir =>
                {
                    satir.Spacing(16);
                    satir.RelativeItem().Column(k => Kirilim(k, Dil.T("Oda tipine göre oda geliri"), r.OdaTipleri, para: true));
                    satir.RelativeItem().Column(k => Kirilim(k, Dil.T("Satış kanalı"), r.Kanallar, para: true));
                });
                c.Item().Row(satir =>
                {
                    satir.Spacing(16);
                    satir.RelativeItem().Column(k => Kirilim(k, Dil.T("Ekstra hizmetler"), r.Ekstralar, para: true));
                    satir.RelativeItem().Column(k => Kirilim(k, Dil.T("Misafir uyruğu"), r.Uyruklar, para: false));
                });

                // Son 12 ay
                c.Item().Element(Baslik).Text(Dil.T("Son 12 ay"));
                c.Item().Table(t =>
                {
                    t.ColumnsDefinition(cd => { cd.RelativeColumn(2); cd.RelativeColumn(2); cd.RelativeColumn(); });
                    t.Header(h =>
                    {
                        h.Cell().Element(BaslikHucresi).Text(Dil.T("Ay"));
                        h.Cell().Element(BaslikHucresi).AlignRight().Text(Dil.T("Toplam gelir"));
                        h.Cell().Element(BaslikHucresi).AlignRight().Text(Dil.T("Doluluk"));
                    });
                    foreach (var a in r.SonOnIkiAy)
                    {
                        t.Cell().Element(Hucre).Text(a.Ay.ToString("MMMM yyyy", Tr) + (a.Suruyor ? Dil.T(" (devam ediyor)") : ""));
                        t.Cell().Element(Hucre).AlignRight().Text(TL(a.Gelir));
                        t.Cell().Element(Hucre).AlignRight().Text(Dil.Yuzde(Math.Round(a.Doluluk * 100)));
                    }
                });

                // Tahmin
                if (tahmin is not null && tahmin.Gunler.Count > 0)
                {
                    var ort = tahmin.Gunler.Average(g => g.TahminOran);
                    var zirve = tahmin.Gunler.MaxBy(g => g.TahminOran)!;
                    var kesin = tahmin.Gunler.Average(g => g.RezerveOran);
                    c.Item().Element(Baslik).Text(Dil.T("Önümüzdeki 30 gün · ML.NET doluluk tahmini"));
                    c.Item().Background(Krem).Padding(10).Column(k =>
                    {
                        k.Item().Text(Dil.F("Beklenen ortalama doluluk: %{0}   (bugün itibarıyla kesin rezervasyon: %{1})", Math.Round(ort * 100), Math.Round(kesin * 100)));
                        k.Item().Text(Dil.F("En yoğun gün: {0} · %{1}", zirve.Tarih.ToString("d MMMM dddd", Tr), Math.Round(zirve.TahminOran * 100)));
                        k.Item().PaddingTop(4).Text(Dil.F("Model: SDCA regresyon, {0:N0} örnek, geçmiş ortalama hata ±%{1:0.0}", tahmin.EgitimOrnekSayisi, tahmin.OrtalamaHataYuzde))
                            .FontSize(8).FontColor(Soluk);
                    });
                }
            });

            sayfa.Footer().AlignCenter().Text(t =>
            {
                t.Span(Dil.T("Solenna Bay Hotel & Spa · Gizli — yalnızca şirket içi kullanım · Sayfa ")).FontSize(8).FontColor(Soluk);
                t.CurrentPageNumber().FontSize(8).FontColor(Soluk);
            });
        }));

    private static void Kirilim(ColumnDescriptor c, string baslik, List<KirilimSatiri> satirlar, bool para)
    {
        c.Item().Element(Baslik).Text(baslik);
        if (satirlar.Count == 0)
        {
            c.Item().PaddingTop(4).Text(Dil.T("Bu dönemde kayıt yok.")).FontColor(Soluk);
            return;
        }
        c.Item().Table(t =>
        {
            t.ColumnsDefinition(cd => { cd.RelativeColumn(3); cd.RelativeColumn(2); cd.ConstantColumn(40); });
            foreach (var s in satirlar)
            {
                t.Cell().Element(Hucre).Column(h =>
                {
                    h.Item().Text(Dil.T(s.Ad));
                    h.Item().Text(s.Ek).FontSize(7.5f).FontColor(Soluk);
                });
                t.Cell().Element(Hucre).AlignRight().AlignMiddle().Text(para ? TL(s.Deger) : s.Deger.ToString("N0", Tr));
                t.Cell().Element(Hucre).AlignRight().AlignMiddle().Text(Dil.Yuzde(Math.Round(s.Oran * 100))).FontColor(Soluk);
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
