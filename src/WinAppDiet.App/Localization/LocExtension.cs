using System.Windows.Data;
using System.Windows.Markup;

namespace WinAppDiet.App.Localization;

/// <summary>XAML에서 {loc:Loc 키}로 쓴다.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class LocExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{key}]") { Source = Localizer.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
