using Avalonia.Controls;
using Avalonia.Controls.Templates;
using SolennaBay.ViewModels;

namespace SolennaBay;

/// <summary>
/// "SolennaBay.ViewModels.XxxViewModel" için "SolennaBay.Views.XxxView" sınıfını bulup oluşturur.
/// Böylece sayfa değiştirmek için sadece ViewModel'i değiştirmek yeterli olur.
/// </summary>
public class ViewLocator : IDataTemplate
{
    public Control? Build(object? param)
    {
        if (param is null)
            return null;

        var ad = param.GetType().FullName!.Replace("ViewModel", "View", StringComparison.Ordinal);
        var tip = Type.GetType(ad);

        if (tip != null)
            return (Control)Activator.CreateInstance(tip)!;

        return new TextBlock { Text = "Görünüm bulunamadı: " + ad };
    }

    public bool Match(object? data) => data is ViewModelBase;
}
