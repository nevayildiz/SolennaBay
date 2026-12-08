using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace SolennaBay.Views;

/// <summary>
/// Touchpad ile kaydırırken takvim ve sayı kutularının kontrolsüz ilerlemesini engeller.
/// Avalonia'nın takvimi gelen HER tekerlek olayında bir ay atlar; touchpad ise tek bir iki parmak
/// hareketinde onlarca küçük olay (ve hareket bittikten sonra "momentum" olayları) gönderir.
/// Burada olaylar biriktirilir ve en fazla belirli aralıklarla tek adım atılır.
/// App başlarken bir kez <see cref="Etkinlestir"/> çağrılır; tüm pencerelerdeki kontroller için geçerlidir.
/// </summary>
public static class KaydirmaYavaslatici
{
    private static readonly TimeSpan AdimAraligi = TimeSpan.FromMilliseconds(280);
    private static DateTime _sonAdim = DateTime.MinValue;
    private static double _birikim;

    public static void Etkinlestir()
    {
        // Tunnel: olay kontrolün kendi işleyicisine ulaşmadan önce yakalanır
        InputElement.PointerWheelChangedEvent.AddClassHandler<Calendar>(TakvimTekerlegi, RoutingStrategies.Tunnel);
        InputElement.PointerWheelChangedEvent.AddClassHandler<NumericUpDown>(SayiTekerlegi, RoutingStrategies.Tunnel);
    }

    /// <summary>Biriken hareket bir adımı geçtiyse ve son adımdan beri yeterli süre olduysa yönü döner (+1/-1), yoksa 0.</summary>
    private static int AdimAl(double deltaY)
    {
        var simdi = DateTime.UtcNow;
        if (simdi - _sonAdim < AdimAraligi)
        {
            _birikim = 0; // momentum olaylarını yut
            return 0;
        }

        _birikim += deltaY;
        if (Math.Abs(_birikim) < 1) return 0;

        int yon = _birikim > 0 ? 1 : -1;
        _birikim = 0;
        _sonAdim = simdi;
        return yon;
    }

    private static void TakvimTekerlegi(Calendar takvim, PointerWheelEventArgs e)
    {
        e.Handled = true; // takvimin "her olayda bir ay" davranışı çalışmasın

        int yon = AdimAl(e.Delta.Y);
        if (yon == 0) return;

        int ileri = -yon; // yukarı kaydırma = önceki ay (takvimin varsayılan yönü)
        var hedef = takvim.DisplayMode switch
        {
            CalendarMode.Year => takvim.DisplayDate.AddYears(ileri),
            CalendarMode.Decade => takvim.DisplayDate.AddYears(10 * ileri),
            _ => takvim.DisplayDate.AddMonths(ileri)
        };

        // Seçilebilir aralığın dışına çıkma (ör. geçmiş aylar)
        if (takvim.DisplayDateStart is DateTime bas && hedef < new DateTime(bas.Year, bas.Month, 1)) return;
        if (takvim.DisplayDateEnd is DateTime son && hedef > son) return;

        takvim.DisplayDate = hedef;
    }

    private static void SayiTekerlegi(NumericUpDown kutu, PointerWheelEventArgs e)
    {
        // Odaklanmamış kutunun üzerinden geçerken sayfa kaydırılsın, değer değişmesin
        if (!kutu.IsKeyboardFocusWithin) return;

        e.Handled = true;
        int yon = AdimAl(e.Delta.Y);
        if (yon == 0) return;

        var yeni = (kutu.Value ?? kutu.Minimum) + yon * kutu.Increment;
        kutu.Value = Math.Clamp(yeni, kutu.Minimum, kutu.Maximum);
    }
}
