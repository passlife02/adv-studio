using System.Windows;
using System.Windows.Controls;

namespace AdvRuntime;

/// <summary>只有字符串内容才套文字模板；卡片、选项等 UIElement 内容原样显示。</summary>
public sealed class ButtonContentTemplateSelector : DataTemplateSelector
{
    public DataTemplate? TextTemplate { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container)
        => item is string ? TextTemplate : null;
}
