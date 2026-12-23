using System.Text.Json;
using SolennaBay.Services;

namespace SolennaBay.Data;

/// <summary>appsettings.json dosyasını okur (bağlantı cümlesi, yapay zeka anahtarı).</summary>
public static class Ayarlar
{
    /// <summary>
    /// Ayar dosyasının kullanıcıya özel klasörü. Kurulum paketiyle (.dmg) gelen uygulamada
    /// gizli bilgiler uygulamanın içine konmaz; kullanıcı dosyayı bu klasöre koyar.
    /// macOS: ~/Library/Application Support/SolennaBay
    /// </summary>
    public static string KullaniciKlasoru =>
        OperatingSystem.IsMacOS()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                           "Library", "Application Support", "SolennaBay")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SolennaBay");

    private static readonly Lazy<JsonDocument> Belge = new(() =>
    {
        // 1) Uygulamanın yanındaki dosya (Rider'dan çalıştırırken bin klasörüne kopyalanır)
        // 2) Kullanıcı klasöründeki dosya (kurulum paketiyle gelen uygulama)
        var adaylar = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "appsettings.json"),
            Path.Combine(KullaniciKlasoru, "appsettings.json"),
        };
        var yol = adaylar.FirstOrDefault(File.Exists);
        if (yol is null)
            throw new FileNotFoundException(Dil.F(
                "appsettings.json bulunamadı. Gizli bilgiler (veritabanı şifresi, API anahtarı) içerdiği için bu dosya " +
                "uygulamayla birlikte dağıtılmaz. appsettings.example.json dosyasını appsettings.json adıyla şu klasöre " +
                "kopyalayıp kendi bilgilerinizi yazın, sonra uygulamayı yeniden başlatın: {0}", KullaniciKlasoru),
                adaylar[1]);
        return JsonDocument.Parse(File.ReadAllText(yol));
    });

    public static string BaglantiCumlesi => Oku("ConnectionStrings", "OtelDb")
        ?? throw new InvalidOperationException("appsettings.json içinde ConnectionStrings:OtelDb tanımlı değil.");

    public static string? YapayZekaSaglayici => Oku("YapayZeka", "Saglayici");

    public static string? YapayZekaApiAnahtari => Oku("YapayZeka", "ApiAnahtari");

    public static string? YapayZekaModel => Oku("YapayZeka", "Model");

    private static string? Oku(string bolum, string anahtar) =>
        Belge.Value.RootElement.TryGetProperty(bolum, out var b) && b.TryGetProperty(anahtar, out var d)
            ? d.GetString()
            : null;
}
