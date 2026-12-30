using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private sealed class CaptureItem
        {
            public string Text, Path;
            public BitmapSource Image;
            public bool Area;
            public readonly DateTime At = DateTime.Now;
            public long ImageBytes { get { return Image == null ? 0 : (long)Image.PixelWidth * Image.PixelHeight * 4; } }
        }

        // Session only. Always keep the latest image, even on very large displays.
        private readonly List<CaptureItem> captures = new List<CaptureItem>();
        private int captureIndex;
        private Action paintResult;

        private void RememberResult(string text, string path, BitmapSource image, bool area)
        {
            // Pinning a screenshot and completing a transcription update an existing item.
            captures.RemoveAll(item => (image != null && item.Image == image) ||
                (path != null && item.Path == path && item.Text == path && item.Image == null));
            captures.Insert(0, new CaptureItem { Text = text, Path = path, Image = image, Area = area });
            while (captures.Count > 6 || (captures.Count > 1 && captures.Sum(item => item.ImageBytes) > 48L * 1024 * 1024))
                captures.RemoveAt(captures.Count - 1);
            SelectCapture(0);
        }

        private void SelectCapture(int index)
        {
            captureIndex = Math.Max(0, Math.Min(index, captures.Count - 1));
            var item = captures.ElementAtOrDefault(captureIndex);
            captureImage = item == null ? null : item.Image;
            captureIsArea = item != null && item.Area;
            captureResult = item == null ? null : item.Text;
            capturePath = item == null ? null : item.Path;
            if (paintResult != null) paintResult();
        }

        private void OpenCapturedFile(bool reveal)
        {
            if (capturePath == null) return;
            Safe(L.T("capture"), () => { using (Process.Start(NoticeFileCommand(capturePath, reveal))) { } });
        }

        private void PreviewCapture()
        {
            var image = captureImage;
            if (image == null || dialogDepth > 0) return;
            dialogDepth++;
            try
            {
                var picture = new Image { Source = image, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
                    MaxWidth = SystemParameters.WorkArea.Width * .85, MaxHeight = SystemParameters.WorkArea.Height * .78 };
                RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
                var help = Ui.Text(image.PixelWidth + " × " + image.PixelHeight + "    ·    " + L.T("capture.preview.close"), 12, "Muted");
                help.Margin = new Thickness(6,10,6,2);
                help.HorizontalAlignment = HorizontalAlignment.Center;
                var popup = new Window { Owner = this, Title = L.T("snapshot"), WindowStyle = WindowStyle.None,
                    Background = Ui.Brush("Background"), WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                    Cursor = Cursors.Hand, Content = new Border { Child = Ui.Stack(picture, help), Padding = new Thickness(10),
                        BorderThickness = new Thickness(1), BorderBrush = Ui.Brush("AccentEdge") } };
                popup.MouseLeftButtonUp += (s,e) => popup.Close();
                popup.PreviewKeyDown += (s,e) => { if (e.Key == Key.Escape) popup.Close(); };
                if (settings.Animate) popup.Loaded += (s,e) => AnimateArrival((UIElement)popup.Content, 0, 6);
                popup.ShowDialog();
            }
            finally { dialogDepth--; }
        }

        private void SaveCaptureImage()
        {
            if (captureImage == null) return;
            var image = captureImage;
            var dialog = new Microsoft.Win32.SaveFileDialog {
                InitialDirectory=Store.MediaFolder(settings,settings.ShotFolder),Filter = "PNG (*.png)|*.png", FileName = "Naro-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png"
            };
            if (!Choose(dialog)) return;
            Safe(L.T("snapshot"), () =>
            {
                using (var stream = File.Create(dialog.FileName)) SaveShotImage(image, stream);
                if (captureImage == image) Result(dialog.FileName, dialog.FileName, image, captureIsArea);
                SetStatus(L.T("capture.png.saved"));
            });
        }

        private void CaptureToNote()
        {
            if (resultBox == null) return;
            string text = resultBox.SelectionLength > 0 ? resultBox.SelectedText : resultBox.Text;
            if (string.IsNullOrWhiteSpace(text)) return;
            if (text.Length > 250000) { SetStatus(L.T("capture.note.limit")); return; }
            data.Notes.Insert(0, new Note { Title = L.T("capture.note.title", DateTime.Now), Text = text });
            data.SelectedNote = 0;
            Changed();
            SaveWorkspace();
            Navigate("work", "notes", true);
        }

        private Button ToolIcon(string symbol, string label, Action run, bool reverse = false)
        {
            var button = Small("", label, run);
            var icon = Surface.Glyph(symbol, "KeyInk", 16);
            if (reverse) icon.LayoutTransform = new ScaleTransform(-1, 1);
            button.Content = icon;
            button.Width = 28;
            button.Padding = new Thickness(2);
            return button;
        }

        private Border CaptureResults()
        {
            var title = Single(L.T("capture.results"), 15, "Ink");
            var count = Single("", 12, "Muted");
            count.VerticalAlignment = VerticalAlignment.Center;
            var older = ToolIcon("chevron", L.T("capture.older"), () => SelectCapture(captureIndex + 1), true);
            var newer = ToolIcon("chevron", L.T("capture.newer"), () => SelectCapture(captureIndex - 1));
            var clear = ToolIcon("close", L.T("capture.clear"), () =>
            {
                if (!settings.SkipConfirmations && !Confirm(L.T("capture.clear.confirm"))) return;
                captures.Clear();
                SelectCapture(0);
            });
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Children = {
                older, count, newer, ToolIcon("folder", L.T("recordings.folder"), OpenOutput), clear } };
            var header = CardTop("clipboard", title, tools);
            header.Margin = new Thickness(0, -3, 0, 5);
            resultBox = Ui.Editor("", L.T("capture.result"), 92);
            resultBox.Margin = new Thickness(0);
            resultBox.IsReadOnly = resultBox.IsInactiveSelectionHighlightEnabled = true;
            var preview = new Image { Stretch = Stretch.Uniform, Height = 88, Margin = new Thickness(2) };
            RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.HighQuality);
            var enlarge = Ui.Button(L.T("capture.preview"), PreviewCapture);
            enlarge.Content = preview;
            enlarge.Margin = enlarge.Padding = new Thickness(0);
            enlarge.Background = Brushes.Transparent;
            enlarge.ToolTip = L.T("capture.preview");
            var emptyLabel = Ui.Text(L.T("capture.empty"), 13, "Ink", true);
            var emptyHint = Ui.Text(L.T("capture.session"), 12, "Muted");
            emptyLabel.TextAlignment = emptyHint.TextAlignment = TextAlignment.Center;
            emptyLabel.Margin = new Thickness(0, 7, 0, 3);
            var empty = Ui.Stack(Surface.Glyph("clipboard", "KeyInk", 21), emptyLabel, emptyHint);
            empty.VerticalAlignment = VerticalAlignment.Center;
            var pane = new Grid { Height = 92, Children = { resultBox, enlarge, empty } };
            var well = new Border { Background = Ui.Brush("Well"), CornerRadius = new CornerRadius(10), Child = pane };
            var description = Single("", 11, "Muted");
            description.Margin = new Thickness(3, 4, 3, 7);
            copyResult = Ui.Button(L.T("copy"), async () =>
            {
                var image = captureImage;
                if (image != null)
                {
                    if (await WriteClipboard(() => Clipboard.SetImage(image))) SetStatus(L.T("screenshot.copied.to.the.clipboard"));
                }
                else await CopyText(resultBox.SelectionLength > 0 ? resultBox.SelectedText : captureResult);
            }, true);
            openResult = Ui.Button(L.T("open.file"), () => OpenCapturedFile(false));
            var reveal = ToolIcon("folder", L.T("show.in.file.explorer"), () => OpenCapturedFile(true));
            var pinImage = ToolIcon("pin", L.T("screenshot.pin"), async () => await PinScreenshot(captureImage, capturePath));
            var saveImage = ToolIcon("download", L.T("capture.save.png"), SaveCaptureImage);
            var note = Ui.Button(L.T("capture.to.note"), CaptureToNote);
            var translate=Ui.Button(L.T("win.translate"),()=>TranslationWindow(resultBox.SelectionLength>0?resultBox.SelectedText:captureResult));
            var view=Ui.Button(L.T("files.preview"),()=>PreviewFile(capturePath));
            var actions = Ui.Row(copyResult, openResult, view, note, translate, saveImage, pinImage, reveal);
            paintResult = () =>
            {
                var entry = captures.ElementAtOrDefault(captureIndex);
                bool hasImage = captureImage != null;
                bool hasFile = !string.IsNullOrEmpty(capturePath);
                bool hasText = !hasImage && captureResult != capturePath && !string.IsNullOrWhiteSpace(captureResult);
                resultBox.Text = captureResult ?? "";
                resultBox.Select(0, 0);
                resultBox.ScrollToHome();
                empty.Visibility = entry == null ? Visibility.Visible : Visibility.Collapsed;
                description.Visibility = entry == null ? Visibility.Collapsed : Visibility.Visible;
                resultBox.Visibility = hasImage || entry == null ? Visibility.Collapsed : Visibility.Visible;
                preview.Source = captureImage;
                enlarge.Visibility = hasImage ? Visibility.Visible : Visibility.Collapsed;
                older.IsEnabled = captureIndex + 1 < captures.Count;
                newer.IsEnabled = captureIndex > 0;
                older.Visibility = newer.Visibility = count.Visibility = captures.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                count.Text = (captures.Count - captureIndex) + " / " + captures.Count;
                clear.Visibility = entry == null ? Visibility.Collapsed : Visibility.Visible;
                openResult.IsEnabled = hasFile;
                view.Visibility=hasFile && !hasImage ? Visibility.Visible : Visibility.Collapsed;
                openResult.Visibility = reveal.Visibility = hasFile ? Visibility.Visible : Visibility.Collapsed;
                pinImage.Visibility = captureIsArea ? Visibility.Visible : Visibility.Collapsed;
                saveImage.Visibility = hasImage ? Visibility.Visible : Visibility.Collapsed;
                translate.Visibility = note.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
                copyResult.IsEnabled = entry != null;
                actions.Visibility = entry == null ? Visibility.Collapsed : Visibility.Visible;
                copyResult.ToolTip = L.T(hasImage ? "copy.screenshot" : hasText ? "copy.text" : "copy.path");
                System.Windows.Automation.AutomationProperties.SetName(copyResult, (string)copyResult.ToolTip);
                copyResult.Content = L.T(!hasImage && !hasText ? "copy.path" : "copy");
                description.Text = entry == null ? "" : entry.At.ToString("HH:mm:ss") +
                    (hasImage ? "   ·   " + captureImage.PixelWidth + " × " + captureImage.PixelHeight : "") +
                    (hasText ? "   ·   " + L.T("editor.characters", captureResult.Length) : "") +
                    (hasFile ? "   ·   " + Path.GetFileName(capturePath) : "");
                description.ToolTip = capturePath ?? description.Text;
                if (entry != null && pane.IsLoaded) AnimateArrival(pane, 0, 5);
            };
            paintResult();
            return Ui.Card(Ui.Stack(header, well, description, actions), 11);
        }
    }
}
