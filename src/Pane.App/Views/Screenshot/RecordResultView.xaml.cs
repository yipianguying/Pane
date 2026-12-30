using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Pane.Contracts;
using Pane.Hosting;
using Pane.Localization;
using Pane.Settings;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;

namespace Pane.Views.Screenshot;

/// <summary>
/// 录完的结果卡片（PANE-29）。宿主 <see cref="Apply"/> 一个结果后显示；8 秒后发 <see cref="IPanelView.CloseRequested"/>（鼠标停在上面时不计时）。
/// 按钮只发事件：复制文件、打开、在资源管理器中显示由宿主做，做完宿主收起卡片。
/// </summary>
public sealed partial class RecordResultView : UserControl, IPanelView
{
    public const double CardWidth = 300;

    public event EventHandler<Size>? SizeRequested;
    public event EventHandler? CloseRequested;
    public event EventHandler? CopyClicked, OpenClicked, RevealClicked;
    public UIElement? DragRegion => null;

    readonly DispatcherTimer autoClose = new() { Interval = TimeSpan.FromSeconds(8) };

    public RecordResultView()
    {
        InitializeComponent();
        autoClose.Tick += (_, _) => { autoClose.Stop(); CloseRequested?.Invoke(this, EventArgs.Empty); };
        PointerEntered += (_, _) => autoClose.Stop();
        PointerExited += (_, _) => autoClose.Start();
        foreach (var (button, tip) in new[] { (OpenButton, Strings.Common_Open), (RevealButton, Strings.Clipboard_RevealInExplorer), (CloseButton, Strings.Common_Close) })
        {
            ToolTipService.SetToolTip(button, tip);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, tip);
        }
    }

    public RecordingResult? Result { get; private set; }

    public Size PreferredSize
    {
        get
        {
            Root.Measure(new Size(CardWidth, double.PositiveInfinity));
            return new Size(CardWidth, Math.Ceiling(Root.DesiredSize.Height));
        }
    }

    public void Apply(RecordingResult result)
    {
        Result = result;
        if (result.Poster is { } poster)
        {
            var bitmap = new WriteableBitmap(poster.Width, poster.Height);
            using (var stream = bitmap.PixelBuffer.AsStream()) stream.Write(poster.Pixels, 0, poster.Pixels.Length);
            bitmap.Invalidate();
            Poster.Source = bitmap;
            PosterPlaceholder.Visibility = Visibility.Collapsed;
        }
        else
        {
            Poster.Source = null;
            PosterPlaceholder.Visibility = Visibility.Visible;
        }
        var time = RecordBarView.Time(result.Duration);
        DurationText.Text = time;
        NameText.Text = Path.GetFileName(result.Path);
        ToolTipService.SetToolTip(NameText, result.Path);
        MetaText.Text = $"{(result.Format == RecordFormat.Gif ? "GIF" : "MP4")} · {time} · {Bytes(result.Bytes)}";
        autoClose.Stop();
        autoClose.Start();
    }

    static string Bytes(long bytes) => bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : bytes >= 1L << 20 ? $"{bytes / 1048576.0:0.0} MB" : $"{Math.Max(1, bytes / 1024)} KB";

    void OnCopy(object sender, RoutedEventArgs e) => CopyClicked?.Invoke(this, EventArgs.Empty);
    void OnOpen(object sender, RoutedEventArgs e) => OpenClicked?.Invoke(this, EventArgs.Empty);
    void OnReveal(object sender, RoutedEventArgs e) => RevealClicked?.Invoke(this, EventArgs.Empty);
    void OnClose(object sender, RoutedEventArgs e) { autoClose.Stop(); CloseRequested?.Invoke(this, EventArgs.Empty); }

    public void OnShowing(PanelShowContext context) { }
    public void OnShown() { autoClose.Stop(); autoClose.Start(); }
    public void OnHidden() { autoClose.Stop(); Poster.Source = null; }
    internal void RequestSize() => SizeRequested?.Invoke(this, PreferredSize);
}
