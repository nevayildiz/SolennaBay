namespace SolennaBay.Models;

// Veritabanında metin olarak saklanırlar (ör. 'Konakliyor'). Değer adları SQL'deki CHECK kısıtlarıyla birebir aynıdır.

public enum KullaniciRolu { Misafir, Resepsiyon, Yonetici, KatHizmetleri, Muhasebe }

public enum OdaDurumu { Bos, Dolu, Temizlikte, Arizali }

public enum Manzara { Deniz, Bahce }

public enum RezervasyonDurumu { Opsiyonlu, Onayli, Konakliyor, Tamamlandi, Iptal }

public enum RezervasyonKanali { Resepsiyon, Online }

public enum EkstraKategori { Transfer, Spa, Restoran, Minibar, GecCikis, Diger }

public enum OdemeYontemi { Nakit, Kart, Havale, Online }

/// <summary>İşlem geçmişine (islem_gecmisi) yazılan olay türleri.</summary>
public enum IslemTuru { Rezervasyon, CheckIn, CheckOut, Iptal, Odeme, Ekstra, OdaDurumu, Misafir, Personel, Fiyat }
