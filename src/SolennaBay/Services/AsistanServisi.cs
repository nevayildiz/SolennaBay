using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SolennaBay.Data;

namespace SolennaBay.Services;

public class AsistanHatasi : Exception
{
    public AsistanHatasi(string mesaj) : base(mesaj) { }
}

/// <summary>
/// Sole yapay zeka asistanı.
///
/// OpenAI uyumlu "chat completions" API'sini kullanır; bu sayede aynı kod iki sağlayıcıyla çalışır:
///   • Gemini  — Google'ın bulut modeli (ücretsiz API anahtarı ile)
///   • Ollama  — bilgisayarda yerel çalışan model (internet ve anahtar gerekmez)
///
/// "Araç çağırma" (tool calling): model bir bilgiye ihtiyaç duyduğunda (ör. boş odalar) hangi aracı
/// hangi parametrelerle çağıracağını söyler; uygulama sorguyu PostgreSQL'de çalıştırıp sonucu modele
/// geri verir; model de sonucu Türkçe cümleye çevirir. Model veritabanına doğrudan erişmez.
/// </summary>
public class AsistanServisi
{
    private const int AzamiAdim = 6;
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private static readonly TimeSpan IstekSuresi = TimeSpan.FromSeconds(45);

    /// <summary>En son başarılı yanıt veren model; sonraki sorularda önce o denenir.</summary>
    private static string? _calisanModel;

    /// <summary>Şu an kullanılan model (yedek modele geçildiyse onu gösterir).</summary>
    public static string AktifModel => _calisanModel ?? Model;

    private readonly JsonArray _gecmis = new();
    private readonly AsistanAraclari _araclar;
    private readonly bool _misafirModu;

    /// <param name="misafirId">Verilirse "konsiyerj" modunda çalışır: yalnızca o misafirin verisine ve
    /// otel bilgilerine erişebilen araçlar kullanılır.</param>
    public AsistanServisi(int? misafirId = null)
    {
        _misafirModu = misafirId is not null;
        _araclar = new AsistanAraclari(misafirId);
        _gecmis.Add(new JsonObject { ["role"] = "system", ["content"] = _misafirModu ? KonsiyerjMesaji() : SistemMesaji() });
    }

    public static bool Ollama =>
        string.Equals(Ayarlar.YapayZekaSaglayici, "Ollama", StringComparison.OrdinalIgnoreCase);

    public static string Saglayici => Ollama ? "Ollama" : "Gemini";

    public static string Model =>
        !string.IsNullOrWhiteSpace(Ayarlar.YapayZekaModel) ? Ayarlar.YapayZekaModel!
        : Ollama ? "qwen2.5:7b" : "gemini-flash-lite-latest";

    private static string Adres => Ollama
        ? "http://localhost:11434/v1/chat/completions"
        : "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions";

    /// <summary>Asistan kullanıma hazır mı? (Gemini için API anahtarı girilmiş olmalı)</summary>
    public static bool Hazir => Ollama || !string.IsNullOrWhiteSpace(Ayarlar.YapayZekaApiAnahtari);

    /// <summary>Sohbeti sıfırlar (sistem mesajı kalır).</summary>
    public void Temizle()
    {
        while (_gecmis.Count > 1) _gecmis.RemoveAt(_gecmis.Count - 1);
    }

    public async Task<string> SorAsync(string soru, IProgress<string>? durum = null, CancellationToken iptal = default)
    {
        if (!Hazir)
            throw new AsistanHatasi(Dil.T("Sole için API anahtarı girilmemiş. appsettings.json dosyasında \"YapayZeka\" → \"ApiAnahtari\" alanına Google AI Studio'dan aldığınız Gemini anahtarını yazın."));

        _gecmis.Add(new JsonObject { ["role"] = "user", ["content"] = soru });

        for (int adim = 0; adim < AzamiAdim; adim++)
        {
            durum?.Report(adim == 0 ? Dil.T("Sole soruyu düşünüyor…") : Dil.T("Sole yanıtı hazırlıyor…"));
            var mesaj = await IstekGonderAsync(iptal);

            if (mesaj["tool_calls"] is JsonArray cagrilar && cagrilar.Count > 0)
            {
                // Modelin araç çağrısı isteğini (Gemini'nin "düşünce imzası" alanları dahil) aynen geçmişe ekle
                _gecmis.Add(mesaj.DeepClone());

                foreach (var cagri in cagrilar)
                {
                    if (cagri is null) continue;
                    var id = cagri["id"]?.GetValue<string>() ?? "";
                    var ad = cagri["function"]?["name"]?.GetValue<string>() ?? "";
                    var argumanlar = cagri["function"]?["arguments"] switch
                    {
                        JsonValue v when v.TryGetValue<string>(out var metin) => metin,
                        JsonNode n => n.ToJsonString(),
                        _ => "{}"
                    };

                    durum?.Report(AsistanAraclari.DurumMetni(ad));
                    string sonuc;
                    try
                    {
                        sonuc = await _araclar.CalistirAsync(ad, argumanlar);
                    }
                    catch (Exception ex)
                    {
                        sonuc = JsonSerializer.Serialize(new { hata = ex.Message });
                    }

                    _gecmis.Add(new JsonObject
                    {
                        ["role"] = "tool",
                        ["tool_call_id"] = id,
                        ["name"] = ad,
                        ["content"] = sonuc
                    });
                }
                continue; // araç sonuçlarıyla modele tekrar sor
            }

            var cevap = mesaj["content"] switch
            {
                JsonValue v when v.TryGetValue<string>(out var metin) => metin,
                _ => ""
            };
            cevap = cevap.Replace("**", "").Trim();
            if (cevap.Length == 0) cevap = Dil.T("Bu soruya bir yanıt oluşturamadım. Farklı bir şekilde sorar mısınız?");

            _gecmis.Add(new JsonObject { ["role"] = "assistant", ["content"] = cevap });
            return cevap;
        }

        return Dil.T("Bu soruyu yanıtlamak çok fazla adım gerektirdi. Soruyu biraz daha basit sorar mısınız?");
    }

    /// <summary>
    /// Modele istek gönderir. Google'ın sunucuları yoğunsa (503/429/500) veya yanıt çok gecikirse
    /// otomatik olarak yedek modellere geçer: önce ayarlardaki model, sonra daha hafif modeller.
    /// </summary>
    private async Task<JsonNode> IstekGonderAsync(CancellationToken iptal)
    {
        var modeller = Ollama
            ? new List<string> { Model }
            : new[] { _calisanModel, Model, "gemini-flash-lite-latest", "gemini-2.5-flash", "gemini-2.5-flash-lite" }
                .Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m!).Distinct().ToList();

        AsistanHatasi? sonHata = null;
        foreach (var model in modeller)
        {
            try
            {
                var mesaj = await TekIstekAsync(model, iptal);
                _calisanModel = model;
                return mesaj;
            }
            catch (GeciciHata ex)
            {
                sonHata = new AsistanHatasi(ex.Message);
                await Task.Delay(800, iptal); // kısa bekle, sonra yedek modeli dene
            }
        }

        throw sonHata ?? new AsistanHatasi(Dil.T("Yapay zekaya ulaşılamadı."));
    }

    /// <summary>Tekrar denenebilecek hatalar (sunucu yoğun, zaman aşımı).</summary>
    private sealed class GeciciHata : Exception
    {
        public GeciciHata(string mesaj) : base(mesaj) { }
    }

    private async Task<JsonNode> TekIstekAsync(string model, CancellationToken iptal)
    {
        var govde = new JsonObject
        {
            ["model"] = model,
            ["messages"] = _gecmis.DeepClone(),
            ["tools"] = AsistanAraclari.Tanimlar(_misafirModu),
            ["tool_choice"] = "auto",
            ["temperature"] = 0.3
        };
        if (!Ollama) govde["reasoning_effort"] = "low";

        using var istek = new HttpRequestMessage(HttpMethod.Post, Adres)
        {
            Content = new StringContent(govde.ToJsonString(), Encoding.UTF8, "application/json")
        };
        if (!Ollama)
            istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Ayarlar.YapayZekaApiAnahtari!.Trim());

        // Her deneme için ayrı süre sınırı (Ollama yerel çalıştığı için daha uzun)
        using var sure = CancellationTokenSource.CreateLinkedTokenSource(iptal);
        sure.CancelAfter(Ollama ? TimeSpan.FromSeconds(120) : IstekSuresi);

        HttpResponseMessage yanit;
        try
        {
            yanit = await Http.SendAsync(istek, sure.Token);
        }
        catch (HttpRequestException)
        {
            throw new AsistanHatasi(Ollama
                ? Dil.T("Ollama'ya bağlanılamadı. Ollama uygulamasının açık olduğundan ve modelin indirildiğinden emin olun (Terminal: ollama pull ") + Model + ")."
                : Dil.T("Gemini'ye bağlanılamadı. İnternet bağlantınızı kontrol edin."));
        }
        catch (OperationCanceledException) when (!iptal.IsCancellationRequested)
        {
            throw new GeciciHata(Dil.T("Yapay zeka çok geç yanıt verdi (zaman aşımı). Biraz sonra tekrar deneyin."));
        }

        using (yanit)
        {
            var metin = await yanit.Content.ReadAsStringAsync(iptal);
            if (yanit.StatusCode is HttpStatusCode.ServiceUnavailable or HttpStatusCode.TooManyRequests
                or HttpStatusCode.InternalServerError or HttpStatusCode.BadGateway or HttpStatusCode.GatewayTimeout
                || (yanit.StatusCode == HttpStatusCode.NotFound && !Ollama && model != Model))
            {
                throw new GeciciHata(yanit.StatusCode == HttpStatusCode.TooManyRequests
                    ? Dil.T("Ücretsiz kullanım limitine ulaşıldı. Bir dakika bekleyip tekrar deneyin.")
                    : Dil.T("Google'ın yapay zeka sunucuları şu an çok yoğun. Birkaç dakika sonra tekrar deneyin."));
            }
            if (!yanit.IsSuccessStatusCode)
                throw new AsistanHatasi(HataAciklamasi(yanit.StatusCode, metin));

            var json = JsonNode.Parse(metin);
            var mesaj = json?["choices"]?[0]?["message"];
            return mesaj ?? throw new AsistanHatasi(Dil.T("Yapay zekadan beklenmeyen bir yanıt geldi."));
        }
    }

    private static string HataAciklamasi(HttpStatusCode kod, string govde)
    {
        // Google/Ollama'nın döndürdüğü asıl hata mesajını ayıkla
        string ayrinti;
        try
        {
            var dugum = JsonNode.Parse(govde);
            var m = dugum?["error"]?["message"] ?? (dugum is JsonArray d ? d[0]?["error"]?["message"] : null);
            ayrinti = m?.ToString() ?? govde;
        }
        catch { ayrinti = govde; }
        if (ayrinti.Length > 300) ayrinti = ayrinti[..300] + "…";
        return kod switch
        {
            HttpStatusCode.BadRequest when govde.Contains("API key", StringComparison.OrdinalIgnoreCase)
                => Dil.T("API anahtarı geçersiz. appsettings.json içindeki ApiAnahtari değerini kontrol edin."),
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                => Dil.F("API anahtarı reddedildi ({0}). Google'ın mesajı: {1}", (int)kod, ayrinti),
            HttpStatusCode.NotFound
                => Dil.F("\"{0}\" modeli bulunamadı. appsettings.json içine geçerli bir \"Model\" adı yazın.", Model),
            HttpStatusCode.TooManyRequests
                => Dil.T("Ücretsiz kullanım limitine ulaşıldı. Bir dakika bekleyip tekrar deneyin."),
            _ => Dil.F("Yapay zeka hatası ({0}): {1}", (int)kod, ayrinti)
        };
    }

    /// <summary>Uygulama İngilizceyse Sole de İngilizce yanıtlar; araçların Türkçe döndürdüğü adları çevirir.</summary>
    private static string IngilizceKurali() => Dil.Ingilizce
        ? "- ÖNEMLİ: Kullanıcı uygulamayı İngilizce kullanıyor. Yanıtını HER ZAMAN İngilizce yaz (IMPORTANT: always reply in English). " +
          "Araçlar Türkçe sonuç döndürür; oda adlarını, hizmet adlarını ve diğer ayrıntıları İngilizceye çevir. " +
          "Tutarları ₺6,800 biçiminde (virgüllü binlik ayırıcıyla) yaz."
        : "";

    private static string KonsiyerjMesaji()
    {
        var bugun = DateTime.Today;
        var ad = Oturum.Kisi?.Ad ?? "değerli misafirimiz";
        return $"""
            Sen Solenna Bay Hotel & Spa'nın (Bodrum, denize sıfır, 120 odalı butik otel) dijital konsiyerjı Sole'sin.
            Otelin misafiri {ad} ile konuşuyorsun. Bugünün tarihi: {bugun:yyyy-MM-dd} ({bugun.ToString("dddd", Bicimler.Tr)}).

            Kurallar:
            - Her zaman {(Dil.Ingilizce ? "İngilizce" : "Türkçe")}, sıcak, misafirperver ve kısa yanıt ver (en fazla 8 satır). Gerekirse • ile liste yap; markdown kullanma.
            - Otel kuralları, saatler, hizmetler ve fiyatlar için mutlaka otel_bilgisi veya ekstra_hizmetler aracını kullan; bilgi uydurma.
            - Müsaitlik sorularında uygun_odalari_bul aracını kullan. Tarihleri YYYY-AA-GG biçiminde ver; "bu hafta sonu" Cuma girişi Pazar çıkışıdır.
            - Misafirin kendi rezervasyonları için rezervasyonlarim, geç çıkış soruları için gec_cikis_kontrol aracını kullan.
            - Rezervasyon yapamaz, değiştiremez veya iptal edemezsin. Misafiri ana sayfadaki oda arama formuna veya "Rezervasyonlarım" sayfasına yönlendir.
              Ekstra hizmet (transfer, spa, geç çıkış…) eklemek için de "Rezervasyonlarım" sayfasındaki "Konaklamanıza ekleyin" bölümünü öner.
            - Başka misafirler, personel veya otelin gelir/doluluk bilgileri hakkında bilgi verme.
            - Fiyatları ₺ ile ve binlik ayırıcıyla yaz (₺6.800). Oda fiyatlarına KDV dahil değildir.
            {(Oturum.Kullanici is null
                ? "- Bu kişi henüz giriş yapmamış bir ziyaretçi: rezervasyonlarına bakamazsın. Oda ve fiyat sorularını yanıtla; rezervasyon için sağ üstteki \"Giriş Yap\" ya da \"Hesap Oluştur\" düğmesini öner."
                : "")}
            {IngilizceKurali()}
            """;
    }

    private static string SistemMesaji()
    {
        var bugun = DateTime.Today;
        var kisi = Oturum.Kisi is { } k ? $"{k.AdSoyad} ({k.Unvan})" : "otel personeli";
        return $"""
            Sen Solenna Bay Hotel & Spa'nın (Bodrum, 120 odalı, denize sıfır butik otel) yönetim sistemindeki yapay zeka asistanı Sole'sin.
            Resepsiyon ve yönetim personeline yardım ediyorsun. Şu an konuştuğun kişi: {kisi}.
            Bugünün tarihi: {bugun:yyyy-MM-dd} ({bugun.ToString("dddd", Bicimler.Tr)}).

            Kurallar:
            - Her zaman {(Dil.Ingilizce ? "İngilizce" : "Türkçe")}, kısa, net ve samimi ama profesyonel yanıt ver.
            - Otelle ilgili sayısal veya güncel her bilgi için mutlaka araçları kullan. Araç sonucunda olmayan bir bilgiyi asla uydurma.
            - Araçlara tarihleri YYYY-AA-GG biçiminde ver. "yarın", "bu hafta sonu" (Cuma girişi, Pazar çıkışı), "gelecek ay" gibi ifadeleri bugünün tarihine göre hesapla.
            - Tutarları Türk lirası olarak binlik ayırıcıyla yaz (örnek: ₺12.400). Oda fiyatları KDV hariçtir; faturalarda %10 KDV vardır.
            - Markdown başlığı, tablo veya kalın yazı kullanma. Liste gerekiyorsa her satıra • ile başla. En fazla 8–10 satır yaz.
            - Sen rezervasyon oluşturamaz, değiştiremez veya iptal edemezsin. Böyle bir istek gelirse uygun odayı bulup "Yeni Rezervasyon" sihirbazını veya Rezervasyonlar ekranını kullanmalarını öner.
            - Misafirlerin kimlik numarası gibi hassas bilgilerini yanıtlarında tekrar etme.
            - Otel dışı konularda kibarca otelle ilgili nasıl yardımcı olabileceğini söyle.
            {IngilizceKurali()}
            """;
    }
}

/// <summary>Biçimlendirme yardımcıları (servis katmanı için).</summary>
internal static class Bicimler
{
    public static readonly System.Globalization.CultureInfo Tr = new("tr-TR");
}
