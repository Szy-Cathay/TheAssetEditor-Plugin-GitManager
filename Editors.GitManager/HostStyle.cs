using System.Runtime.CompilerServices;
using System.Windows;

namespace Editors.GitManager;

// AE can create the sidebar before BetterUI installs its implicit control styles.
// Style.BasedOn cannot use DynamicResource, so track the type key on the control
// and layer only our local setters and triggers over the current host style.
public static class HostStyle
{
    public static readonly DependencyProperty LayerProperty = DependencyProperty.RegisterAttached(
        "Layer", typeof(Style), typeof(HostStyle), new PropertyMetadata(null, OnLayerChanged));

    private static readonly DependencyProperty BaseStyleProperty = DependencyProperty.RegisterAttached(
        "BaseStyle", typeof(Style), typeof(HostStyle), new PropertyMetadata(null, Apply));

    private static readonly ConditionalWeakTable<Style, ConditionalWeakTable<Style, Style>> Styles = new();

    public static Style? GetLayer(FrameworkElement element) => (Style?)element.GetValue(LayerProperty);
    public static void SetLayer(FrameworkElement element, Style? value) => element.SetValue(LayerProperty, value);

    private static void OnLayerChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var element = (FrameworkElement)sender;
        if (args.NewValue is not Style layer)
        {
            element.ClearValue(BaseStyleProperty);
            element.ClearValue(FrameworkElement.StyleProperty);
            return;
        }
        element.SetResourceReference(BaseStyleProperty, layer.TargetType);
        Apply(element, args);
    }

    private static void Apply(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var element = (FrameworkElement)sender;
        if (GetLayer(element) is not { } layer) return;
        element.Style = element.GetValue(BaseStyleProperty) is Style host ? Combine(layer, host) : layer;
    }

    // Share the result across repeated file rows without retaining a removed theme.
    private static Style Combine(Style layer, Style host) =>
        Styles.GetOrCreateValue(layer).GetValue(host, current =>
        {
            var parent = layer.BasedOn == null ? current : Combine(layer.BasedOn, current);
            var result = new Style(layer.TargetType, parent);
            foreach (var setter in layer.Setters) result.Setters.Add(setter);
            foreach (var trigger in layer.Triggers) result.Triggers.Add(trigger);
            result.Seal();
            return result;
        });
}
