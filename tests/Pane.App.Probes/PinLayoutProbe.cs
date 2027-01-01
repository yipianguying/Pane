using Microsoft.UI.Xaml.Controls;
using Pane.Contracts;
using Pane.Views.Screenshot;

namespace Pane.Views.Screenshot
{
    internal sealed partial class PinTranslation
    {
        internal bool CompleteBlock => incomplete == 0 && layer.Children.Count == 1 &&
            layer.Children[0] is Border { Child: TextBlock { MaxLines: 0 } text } &&
            text.Text == TranslatedText && text.ActualWidth > 0 && text.ActualHeight > 0;
    }

    public sealed partial class ScreenshotPinView
    {
        internal async Task CheckSmallTranslation(TranslationProvider provider)
        {
            var t = EnsureTranslation();
            var block = new OcrBlock(0, "Ext.", new(4, 4, 24, 14), [], 18, 0xFFFFFF, 0, OcrBackdrop.Complex);
            var layout = new OcrLayout(OcrRecognitionResult.FromSystem(block.Text), [block]);
            void Show(string? text) => t.ShowResult(layout, new([new TranslatedItem(0, text,
                text == null ? TranslationProblem.Network : null)], provider));
            Show("扩展名与格式选项");
            DesignHover();
            await Task.Delay(300);
            UpdateLayout();
            if (!t.ShowingTranslation || !t.CompleteBlock || t.Layer.ActualHeight <= 0 ||
                t.Chrome.TransformToVisual(t.Layer).TransformPoint(default).Y < t.Layer.ActualHeight - 1)
                throw new InvalidOperationException("小选区译文被截断或被工具条遮挡");
            var output = await t.ComposeAsync(Image);
            if (output.Width != Image.Width || output.Height != Image.Height || output.Pixels.SequenceEqual(Image.Pixels))
                throw new InvalidOperationException("译文合成失败或改变了图片尺寸");
            ToggleOriginal();
            if (t.ShowingTranslation) throw new InvalidOperationException("切回原图失败");
            ToggleOriginal();
            SetFolded(true);
            SetFolded(false);
            SetPassThrough(true);
            SetPassThrough(false);
            if (translationBarPixels <= 0) throw new InvalidOperationException("恢复贴图时工具条未复原");
            Show(null);
            if (!t.ShowingTranslation || t.CompleteBlock) throw new InvalidOperationException("真实翻译失败未保留标记");
            string longText = new('译', 600);
            Show(longText);
            if (t.State != PinTranslateState.None || t.TranslatedText != longText || translationBarPixels != 0)
                throw new InvalidOperationException("超长译文未完整转交对照窗口");
        }
    }
}

namespace Pane
{
    public sealed partial class App
    {
        // 只在演示实例中使用合成图片和固定译文，不读取屏幕、剪贴板或账户。
        async Task ProbePinLayout()
        {
            try
            {
                var image = new ScreenshotImage(465, 45, new byte[465 * 45 * 4]);
                ScreenshotPinView? pin = null;
                var window = OpenScreenshotPin(new(100, 100, image.Width, image.Height),
                    host => pin = new ScreenshotPinView(this, host, image));
                try
                {
                    await pin!.CheckSmallTranslation(Translator!.Current);
                    if (!secondaries.ContainsKey(SecondaryId.Translate)) throw new InvalidOperationException("对照窗口未打开");
                }
                finally { window.Close(); }
                File.WriteAllText(output + ".pin-layout-result", "通过：小选区排版、工具条、原图切换、图片合成、失败标记和超长译文对照");
            }
            catch (Exception e) { File.WriteAllText(output + ".error", e.ToString()); }
        }
    }
}
