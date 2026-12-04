using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using QuietLog.ViewModels;

namespace QuietLog.Controls;

/// <summary>Shows speech as a speaker row and pins as a small marker in the transcript.</summary>
public sealed partial class TranscriptTemplateSelector : DataTemplateSelector
{
    public DataTemplate? SpeechTemplate { get; set; }
    public DataTemplate? PinTemplate { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item)
        => item is TranscriptRow { IsPin: true } ? PinTemplate : SpeechTemplate;

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container)
        => SelectTemplateCore(item);
}
