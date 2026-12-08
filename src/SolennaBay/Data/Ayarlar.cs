using System.Text.Json;

namespace SolennaBay.Data;

/// <summary>appsettings.json dosyasını okur (bağlantı cümlesi, yapay zeka anahtarı).</summary>
public static class Ayarlar
{
    private static readonly Lazy<JsonDocument> Belge = new(() =>
    {
        var yol = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (!File.Exists(yol))
            throw new FileNotFoundException(
                "appsettings.json bulunamadı. Gizli bilgiler (veritabanı şifresi, API anahtarı) içerdiği için bu dosya " +
                "GitHub'a yüklenmez. src/SolennaBay/appsettings.example.json dosyasını aynı klasöre appsettings.json " +
                "adıyla kopyalayıp kendi bilgilerinizi yazın.", yol);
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
