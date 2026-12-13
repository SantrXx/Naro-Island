using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private readonly List<string> laps = new List<string>();
        private TextBlock dateLabel, reminderPreview, clipState;
        private int repeatUnit; private string repeatCount="1";
        private string timerInput, reminderDateInput, reminderDraft, clipFilter;
        private TextBox timerEntry, searchEntry;
        private ListBox shelfList;
        private Action<IDataObject> dropOnShelf;
        private Button timerAction, watchAction, videoArea, openResult, copyResult;
        

        private void ConfigureEditor(TextBox editor)
        {
            editor.FontSize = settings.EditorSize;
            editor.TextWrapping = settings.WrapText ? TextWrapping.Wrap : TextWrapping.NoWrap;
            editor.HorizontalScrollBarVisibility = settings.WrapText ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        }

        private string Shortcut(string action, string fallback)
        {
            string key;
            return settings.Hotkeys.TryGetValue(action, out key) && !string.IsNullOrWhiteSpace(key) ? key.Replace("+", " + ") : fallback;
        }

        private sealed class MonitorView
        {
            public TextBlock Value;
            public Border Track;
            public Border Fill;
        }

        private void Render()
        {
            brightness=null; internet=themeButton=null;
            pingButton=speedButton=null;
            timerAction = watchAction = videoArea = openResult = copyResult = pinResult = null;
            clockHome = clipState = null; cover = null;
            renderedWork = currentPage == "work" ? workPage : null;
            timerEntry = searchEntry = null;
            dropOnShelf=null;
            shelfList = recents = activityList = reminderList = null;
            resultBox = null;
            videoButton = voiceButton = null;
            weatherLabel = weatherTemp = weatherDetails = pingLabel = speedLabel = layoutLabel = vpnLabel =
                bluetoothLabel = timerLabel = stopwatchLabel = dateLabel = reminderPreview = null;

            monitors.Clear();
            tabs.Children.Clear();
            tabs.Children.Add(Ui.Tab("\uE80F", L.T("overview"), currentPage == "home", () => Navigate("home", null)));
            tabs.Children.Add(Ui.Tab("\uE722", L.T("capture"), currentPage == "capture", () => Navigate("capture", null)));
            tabs.Children.Add(Ui.Tab("\uE8B7", L.T("workspace"), currentPage == "work", () => Navigate("work", null)));
            tabs.Children.Add(Ui.Tab("\uE770", L.T("system"), currentPage == "system", () => Navigate("system", null)));
            switch (currentPage)
            {
                case "capture": content.Content = CapturePage(); break;
                case "work": content.Content = WorkPage(); break;
                case "system":
                    content.Content = SystemPage();
                    if (systemPage == "controls" && !testMode) lastSystemCheck = DateTime.MinValue;
                    break;
                default: content.Content = HomePage(); break;
            }
            content.ScrollToTop();
            RefreshLabels();
        }

        private Border WeatherCard()
        {
            weatherLabel = Ui.Text(settings.City ?? "", 13, "Ink", true);
            weatherLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            weatherLabel.TextWrapping = TextWrapping.NoWrap;
            weatherTemp = Ui.Text("— °C", 18, "Accent", true);
            weatherTemp.Margin = new Thickness(0, 5, 0, 0);
            weatherDetails = Ui.Text("", 11.5, "Muted");
            weatherDetails.TextTrimming = TextTrimming.CharacterEllipsis;
            weatherDetails.MaxHeight = 16;
            var refresh = Ui.IconButton("\uE72C", L.T("refresh.weather"), async () => await RefreshWeather());
            refresh.Width = 29;
            refresh.MinHeight = 27;
            refresh.Margin = new Thickness(0);
            var card = Ui.Card(Ui.Stack(CardTop("\uE706", weatherLabel, refresh), weatherTemp, weatherDetails), 12);
            card.Margin = new Thickness(0, 0, 4, 9);
            if (!testMode && weather == null && !weatherPending && (DateTime.Now - lastWeather).TotalMinutes > 15)
                Dispatcher.BeginInvoke(new Action(async () => await RefreshWeather()));
            return card;
        }

        private static DockPanel CardTop(string icon, TextBlock caption, Button action)
        {
            var row = new DockPanel();
            var glyph = Ui.Icon(icon, "Accent", 15);
            glyph.Margin = new Thickness(0, 0, 8, 0);
            caption.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(action, Dock.Right);
            row.Children.Add(action);
            DockPanel.SetDock(glyph, Dock.Left);
            row.Children.Add(glyph);
            row.Children.Add(caption);
            return row;
        }

        private UIElement HardwareCard()
        {
            var stack = Ui.Stack();
            System.Windows.Automation.AutomationProperties.SetName(stack, L.T("system.load.2"));
            if (!settings.Telemetry)
            {
                stack.Children.Add(Ui.Hint(L.T("monitoring.is.off.in.settings")));
                return Ui.Card(stack);
            }
            var grid = new UniformGrid { Columns = 3 };
            foreach (string name in new[] { L.T("cpu"), L.T("gpu"), L.T("memory") })
            {
                var cell = Ui.Stack(new Viewbox{StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left,Height=17,Child=Ui.Text(name, 12, "Muted", true)});
                cell.Margin = new Thickness(0, 0, 9, 0);
                var value = Ui.Text("—", 13, "Ink", true);
                cell.Children.Add(value);
                var fill = new Border
                {
                    CornerRadius = new CornerRadius(2), Background = Ui.Brush(name == L.T("gpu") ? "Mint" : "Accent"),
                    HorizontalAlignment = HorizontalAlignment.Left, Width = 0
                };
                var track = new Border
                {
                    Background = Ui.Brush("Raised"), Child = fill, Margin = new Thickness(0, 5, 0, 0),
                    Height = 4, CornerRadius = new CornerRadius(2)
                };
                track.ToolTip = L.T("current.usage");
                int idx = monitors.Count;
                track.SizeChanged += (s, e) => { if (idx < metrics.Length) fill.Width = Math.Max(0, metrics[idx] * track.ActualWidth / 100); };
                cell.Children.Add(track);
                monitors.Add(new MonitorView { Value = value, Track = track, Fill = fill });
                grid.Children.Add(cell);
            }
            hudKey=Small("\uE9D9",L.T("fps.enable.access"),() => ToggleHud(true));
            PaintHudKey();
            DockPanel.SetDock(hudKey,Dock.Right);
            stack.Children.Add(new DockPanel{Children={hudKey,grid}});
            return Ui.Card(stack,8);
        }

        private UIElement CapturePage()
        {
            string availability="";
            if(ScreenRecorder.EncoderPath()==null)availability+=L.T("for.mp4.and.mkv.add.ffmpeg");
            try{
                var languages=Capture.OcrLanguages();
                if(languages.Length==0)availability+=L.T("install.an.ocr.language.in.windows");
                else if(!string.IsNullOrEmpty(settings.OcrLanguage) && !languages.Contains(settings.OcrLanguage,StringComparer.OrdinalIgnoreCase))
                    availability+=L.T("choose.an.available.language.in.capture");
            }catch{availability+=L.T("windows.ocr.is.unavailable");}
            if(!VoiceRecorder.SupportsDictation())availability+=L.T("check.your.microphone.in.windows.sound");
            videoButton = Ui.Button(L.T("record.full.screen"), async () => await RunCapture("video", true), true);
            voiceButton = Ui.Button(L.T("dictation"), async () => await ToggleVoice(), true);
            resultBox = Ui.Editor(captureResult, L.T("capture.result"), 86);
            resultBox.IsReadOnly = true;
            resultBox.Tag = L.T("text.or.a.recording.path.will");
            return Ui.Stack(
                Ui.Tiles(2,
                    Ui.Card(Ui.Stack(Ui.Caption("\uE722",L.T("snapshot")),
                        Ui.Button(L.T("select.area"), async () => await RunCapture("shot",false),true),
                        Ui.Button(L.T("full.screen"), async () => await RunCapture("shot",true))),10),
                    Ui.Card(Ui.Stack(Ui.Caption("\uE714",L.T("video")),videoButton,
                        videoArea=Ui.Button(L.T("record.area"),async()=>await RunCapture("video",false))),10)),
                Ui.Card(Ui.Stack(Ui.Caption("\uE8C1",L.T("recognition")),
                    Ui.Tiles(4,Ui.Button(L.T("text"),async()=>await RunCapture("ocr",false)),
                        Ui.Button(L.T("qr.code"),async()=>await RunCapture("qr",false)),voiceButton,
                        Ui.Button("WAV",async()=>await RetryVoice())),
                    Ui.Hint(availability+(string.IsNullOrEmpty(settings.ProtectedKey)?L.T("dictation.saves.a.wav.file.add"):L.T("dictation.sends.audio.to.the.selected")))),10),
                Ui.Card(Ui.Stack(CardTop("\uE8C8",Ui.Heading(L.T("latest.result"), 14), Small("\uED25",L.T("recordings.folder"),OpenOutput)), resultBox,
                    Ui.Row(copyResult = Ui.Button(L.T("copy.text"), async () =>
                    {
                        var image = captureImage;
                        if (image != null)
                        {
                            if (await WriteClipboard(() => Clipboard.SetImage(image))) SetStatus(L.T("screenshot.copied.to.the.clipboard"));
                        }
                        else if (!string.IsNullOrWhiteSpace(captureResult)) await CopyText(captureResult);
                    }),
                    openResult = Ui.Button(L.T("open.file"), () => { if (!string.IsNullOrEmpty(capturePath)) OpenPath(capturePath); }),
                    pinResult = Ui.Button(L.T("screenshot.pin"), async () => await PinScreenshot(captureImage, capturePath))))));
        }

        private UIElement WorkPage()
        {
            var sub = Ui.Sections(
                Ui.Button(L.T("notes"), () => Navigate("work", "notes"), workPage == "notes"),
                Ui.Button(L.T("editor"), () => Navigate("work", "edit"), workPage == "edit"),
                Ui.Button(L.T("clipboard.3"), () => Navigate("work", "clipboard"), workPage == "clipboard"),
                Ui.Button(L.T("shelf"), () => Navigate("work", "shelf"), workPage == "shelf"),
                Ui.Button(L.T("time"), () => Navigate("work", "time"), workPage == "time"));
            UIElement body;
            switch (workPage)
            {
                case "edit": body = EditorPage(); break;
                case "clipboard": body = ClipboardPage(); break;
                case "shelf": body = ShelfPage(); break;
                case "time": body = TimePage(); break;
                default: body = NotesPage(); break;
            }
            return Ui.Stack(sub, body);
        }

        private UIElement NotesPage()
        {
            var noteList = Ui.List(data.Notes.ToArray(), L.T("notes"), 95);
            noteList.DisplayMemberPath = "DisplayTitle";
            var title = Ui.Entry("", L.T("note.title"));
            title.MaxLength = 180; title.Tag = L.T("title");
            var editor = Ui.Editor("", L.T("note.text"), 191);
            editor.Tag = L.T("start.writing");
            ConfigureEditor(editor);
            editor.MaxLength = 250000;
            bool updating = false;
            Action load = () =>
            {
                updating = true;
                var note = (Note)noteList.SelectedItem;
                title.Text = note == null ? "" : note.Title ?? "";
                editor.Text = note == null ? "" : note.Text ?? "";
                if (note != null && data.SelectedNote != noteList.SelectedIndex)
                {
                    data.SelectedNote = noteList.SelectedIndex;
                    Changed();
                }
                updating = false;
            };
            noteList.SelectionChanged += (s, e) => { if (!updating) load(); };
            TextChangedEventHandler edit = (s, e) =>
            {
                if (updating) return;
                var note = noteList.SelectedItem as Note;
                if (note == null)
                {
                    updating = true;
                    note = new Note();
                    data.Notes.Insert(0, note);
                    noteList.ItemsSource = data.Notes.ToArray();
                    data.SelectedNote = noteList.SelectedIndex = 0;
                    updating = false;
                }
                note.Title = title.Text;
                note.Text = editor.Text;
                Changed();
            };
            title.TextChanged += edit;
            editor.TextChanged += edit;
            noteList.SelectedIndex = data.Notes.Count == 0 ? -1 : Math.Max(0, Math.Min(data.SelectedNote, data.Notes.Count - 1));
            if (noteList.SelectedItem != null) noteList.ScrollIntoView(noteList.SelectedItem);
            load();
            return Ui.Stack(noteList,
                Ui.Row(Ui.Button(L.T("new.note"), () =>
                {
                    data.Notes.Insert(0, new Note { Title = L.T("new.note"), Text = "" });
                    noteList.ItemsSource = data.Notes.ToArray();
                    noteList.SelectedIndex = 0;
                    title.Focus(); title.SelectAll(); Changed();
                }, true), Ui.ForSelection(noteList, Ui.Button(L.T("delete"), () =>
                {
                    var note = noteList.SelectedItem as Note;
                    if (note == null || !Confirm(L.T("confirm.delete.note", note))) return;
                    data.Notes.Remove(note); Changed();
                    noteList.ItemsSource = data.Notes.ToArray();
                    noteList.SelectedIndex = data.Notes.Count == 0 ? -1 : 0;
                }))),
                Ui.Card(Ui.Stack(title, editor), 9));
        }

        internal static string ReadEditorFile(string path){
            string value;
            try{value=File.ReadAllText(path,new System.Text.UTF8Encoding(false,true));}
            catch(System.Text.DecoderFallbackException){value=File.ReadAllText(path,System.Text.Encoding.GetEncoding(1251));}
            if(value.IndexOf('\0')!=-1)throw new IOException(L.T("choose.a.text.file"));
            return value;
        }
        private UIElement EditorPage()
        {
            var editor = Ui.Editor(data.Draft, L.T("draft"), 310);
            ConfigureEditor(editor);
            editor.MaxLength = 500000;
            var count = Ui.Hint("");
            Action update = () => count.Text = L.T("editor.characters", editor.Text.Length);
            editor.TextChanged += (s, e) => { data.Draft = editor.Text; update(); Changed(); };
            update();
            return Ui.Stack(
                Ui.Row(Ui.Button(L.T("open.txt"), () =>
                {
                    var dialog = new OpenFileDialog { Filter = L.T("text.files.txt.md.csv.log") };
                    if (Choose(dialog))
                        Safe(L.T("editor"), () =>
                        {
                            if (new FileInfo(dialog.FileName).Length > 4 * 1024 * 1024) throw new IOException(L.T("open.a.text.file.up.to"));
                            string text = ReadEditorFile(dialog.FileName);
                            if (text.Length > editor.MaxLength) throw new IOException(L.T("the.editor.supports.up.to.500"));
                            editor.SelectAll();
                            editor.SelectedText = text;
                            editor.Select(0, 0);
                            editor.ScrollToHome();
                            SetStatus(L.T("editor.opened", Path.GetFileName(dialog.FileName)));
                        });
                }), Ui.Button(L.T("save.txt"), () =>
                {
                    var dialog = new SaveFileDialog { Filter = L.T("utf.8.text.txt"), FileName = "naro.txt" };
                    if (Choose(dialog)) Safe(L.T("editor"), () => File.WriteAllText(dialog.FileName, editor.Text, new System.Text.UTF8Encoding(false)));
                }, true), Ui.Button(L.T("copy"), async () => await CopyText(editor.SelectedText.Length > 0 ? editor.SelectedText : editor.Text))),
                editor, count);
        }

        private UIElement ClipboardPage()
        {
            var filter = searchEntry = Ui.Entry(clipFilter, L.T("search.clipboard.history"));
            filter.Tag = L.T("find.an.entry");
            filter.TextChanged += (s, e) => { clipFilter = filter.Text; RefreshClips(recents.SelectedItem as Clip); };
            clipState = Ui.Hint("");
            clipState.Margin=new Thickness(5,16,5,21);
            recents = Ui.List(new Clip[0], L.T("clipboard.history"), 136);
            var preview = Ui.Editor("", L.T("clipboard.preview"), 95);
            preview.IsReadOnly = true;
            preview.Visibility = Visibility.Collapsed;
            var image = new Image { Height = 95, Stretch = Stretch.Uniform, Visibility = Visibility.Collapsed };
            recents.SelectionChanged += (s, e) =>
            {
                var item = recents == null ? null : recents.SelectedItem as Clip;
                image.Visibility = Visibility.Collapsed;
                image.Source = null;
                preview.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
                preview.Text = item == null ? "" : item.Text ?? (item.Files == null ? L.T("image") : string.Join(Environment.NewLine, item.Files));
                if (item != null && item.Kind == "image")
                {
                    Safe(L.T("clipboard"), () =>
                    {
                        var bitmap = new BitmapImage();
                        bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad;
                        bitmap.UriSource = new Uri(clipboard.ImagePath(item)); bitmap.DecodePixelWidth = 480; bitmap.EndInit();
                        image.Source = bitmap; image.Visibility = Visibility.Visible; preview.Visibility = Visibility.Collapsed;
                    });
                }
            };
            RefreshClips(lastClip);
            Action copy = () => Safe(L.T("clipboard"), () =>
            {
                var item = recents.SelectedItem as Clip;
                if (item == null) return;
                clipboard.Copy(item); SetStatus(L.T("entry.copied.to.the.clipboard"));
                if (settings.CloseAfterCopy && pin.IsChecked != true) Collapse();
            });
            recents.MouseDoubleClick += (s, e) =>
            {
                if (ItemsControl.ContainerFromElement(recents, e.OriginalSource as DependencyObject) != null) copy();
            };
            filter.KeyDown += (s, e) => { if (e.Key == Key.Enter) { copy(); e.Handled = true; } };
            recents.KeyDown += (s, e) => { if (e.Key == Key.Enter) { copy(); e.Handled = true; } };
            return Ui.Stack(
                Ui.Card(Ui.Stack(Ui.Caption("\uE8C8",L.T("clipboard.history")),filter,clipState,recents,preview,image,
                    Ui.Hint(settings.Clipboard ? L.T("enter.to.copy") : L.T("clipboard.history.is.paused.in.settings")))),
                Ui.Row(Ui.ForSelection(recents, Ui.Button(L.T("copy"), copy, true)),
                    Ui.ForSelection(recents, Ui.Button(L.T("pin.or.unpin"), () => ChangeClip("pin"))),
                    Ui.ForSelection(recents, Ui.Button(L.T("delete"), () => ChangeClip("remove"))),
                    Ui.Button(L.T("clear"), () =>
                    {
                        if (!Confirm(L.T("clear.clipboard.history.including.pinned.entries"))) return;
                        Safe(L.T("clipboard"), () => { clipboard.Clear(); lastClip = null; RefreshClips(null); });
                    })));
        }

        private void RefreshClips(Clip selected)
        {
            if (recents == null) return;
            string term = (clipFilter ?? "").Trim();
            var matches = ClipboardOrder().Where(c => term.Length == 0 ||
                (c.Text ?? (c.Files == null ? L.T("image") : string.Join(" ", c.Files)))
                    .IndexOf(term, StringComparison.CurrentCultureIgnoreCase) >= 0).ToArray();
            recents.ItemsSource = matches;
            recents.Visibility = matches.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            recents.SelectedItem = matches.Contains(selected) ? selected : matches.FirstOrDefault();
            clipState.Text = matches.Length > 0 ? "" : term.Length > 0 ? L.T("no.matches") : L.T("clipboard.history.is.empty");
            clipState.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (recents.SelectedItem != null) recents.ScrollIntoView(recents.SelectedItem);
        }

        private void ChangeClip(string action)
        {
            Safe(L.T("clipboard"), () =>
            {
                var item = recents.SelectedItem as Clip;
                if (item == null) return;
                if (action == "pin") item.Pinned = !item.Pinned;
                else clipboard.Entries.Remove(item);
                clipboard.Save(settings.HistoryLimit);
                RefreshClips(item);
            });
        }

        private UIElement ShelfPage(bool compact = false)
        {
            var list = shelfList = Ui.List(data.Shelf.ToArray(), L.T("files.on.the.shelf"), compact ? 48 : 226);
            list.SelectionMode = SelectionMode.Extended;
            if(!compact)list.MinHeight=145;
            var drop = Ui.Card(Ui.Stack(Ui.Caption("\uE8B7",L.T("drop.files.or.folders.here")),
                Ui.Hint(L.T("the.shelf.holds.a.separate.copy"))));
            Action<string[]> add = async paths =>
            {
                if (shelfBusy) return;
                shelfBusy = true;
                SetStatus(L.T("copying.to.the.shelf"));
                int saved = 0;
                try
                {
                    foreach (string path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        try
                        {
                            ShelfItem item = await Task.Run(() => shelf.Add(path));
                            data.Shelf.Insert(0, item);
                            saved++;
                        }
                        catch (Exception e) { Tell(L.T("file.shelf"), Path.GetFileName(path) + " · " + e.Message, true); }
                    }
                    if (shelfList != null) shelfList.ItemsSource = data.Shelf.ToArray();
                    if (saved > 0) { Changed(); SaveWorkspace(); SetStatus(L.T("shelf.added", saved)); }
                }
                finally { shelfBusy = false; }
            };
            dropOnShelf=payload=>{
                if(shelfDragging || shelfBusy || payload==null)return;
                var paths=payload.GetData(DataFormats.FileDrop) as string[];
                if(paths!=null && paths.Length>0)add(paths);
            };
            foreach (UIElement target in new UIElement[] { list, drop })
            {
                target.AllowDrop = true;
                target.DragOver += (s, e) =>
                {
                    e.Effects = !shelfBusy && !shelfDragging && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                    e.Handled = true;
                };
                target.Drop += (s, e) =>
                {
                    e.Effects=DragDropEffects.None;
                    if(!shelfBusy && !shelfDragging && dropOnShelf!=null && e.Data.GetDataPresent(DataFormats.FileDrop) && (e.AllowedEffects&DragDropEffects.Copy)!=0){
                        dropOnShelf(e.Data);
                        e.Effects=DragDropEffects.Copy;
                    }
                    e.Handled = true;
                };
            }
            Point start = new Point();
            list.PreviewMouseLeftButtonDown += (s, e) => start = e.GetPosition(list);
            list.PreviewMouseMove += (s, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed || shelfBusy || shelfDragging ||
                    (Keyboard.Modifiers & ModifierKeys.Shift) != 0 || (e.GetPosition(list) - start).Length < 6) return;
                var items = list.SelectedItems.Cast<ShelfItem>().ToArray();
                if (items.Length == 0) return;
                Safe(L.T("file.shelf"), () =>
                {
                    shelfDragging = true;
                    yieldToShell=true;Topmost=false;
                    dialogDepth++;
                    try
                    {
                        var payload = new DataObject(DataFormats.FileDrop, items.Select(shelf.PathOf).ToArray());
                        if (DragDrop.DoDragDrop(list, payload, DragDropEffects.Copy) == DragDropEffects.Copy && settings.RemoveAfterDrag)
                            RemoveFromShelf(items, list);
                    }
                    finally { dragGrace=DateTime.UtcNow.AddMilliseconds(1000);shelfDragging = false; dialogDepth--; }
                });
            };
            Action remove = () =>
            {
                if (shelfBusy || shelfDragging || list.SelectedItems.Count == 0) return;
                var items = list.SelectedItems.Cast<ShelfItem>().ToArray();
                Safe(L.T("file.shelf"), () => RemoveFromShelf(items, list));
            };
            list.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Delete){e.Handled=true;remove();}};
            if(compact){
                list.Tag=L.T("drop.files.here");
                var bar=new DockPanel();
                var open=Small("\uE72A",L.T("file.shelf"),()=>Navigate("work","shelf"));
                DockPanel.SetDock(open,Dock.Right); bar.Children.Add(open);
                var trash=Ui.ForSelection(list,Small("\uE74D",L.T("remove.from.shelf"),remove));
                trash.Opacity=.4;
                list.SelectionChanged+=(s,e)=>trash.Opacity=trash.IsEnabled?1:.4;
                DockPanel.SetDock(trash,Dock.Right);bar.Children.Add(trash);
                bar.Children.Add(Ui.Text(L.T("file.shelf"),13,"Ink",true));
                return Ui.Stack(bar,list);
            }
            return Ui.Stack(drop, list,
                Ui.Row(Ui.Button(L.T("add.files"), () =>
                {
                    var dialog = new OpenFileDialog { Multiselect = true };
                    if (Choose(dialog)) add(dialog.FileNames);
                }, true), Ui.ForSelection(list, Ui.Button(L.T("open.2"), () =>
                {
                    var item = list.SelectedItem as ShelfItem;
                    if (item != null) Safe(L.T("file.shelf"), () => OpenPath(shelf.PathOf(item)));
                })), Ui.ForSelection(list, Ui.Button(L.T("remove.from.shelf"),remove))));
        }

        private bool shelfDragging,yieldToShell;
        private DateTime dragGrace,nowToCheckShell;
        private void RemoveFromShelf(IEnumerable<ShelfItem> items, ListBox list)
        {
            var failed = new List<string>();
            bool changed = false;
            foreach (var item in items)
            {
                try
                {
                    shelf.Remove(item);
                    changed |= data.Shelf.Remove(item);
                }
                catch (IOException error) { failed.Add(item.Name + " · " + error.Message); }
                catch (UnauthorizedAccessException error) { failed.Add(item.Name + " · " + error.Message); }
            }
            if (changed)
            {
                Changed();
                SaveWorkspace();
                list.ItemsSource = data.Shelf.ToArray();
                if (shelfList != null && shelfList != list) shelfList.ItemsSource = list.ItemsSource;
            }
            if (failed.Count > 0) throw new IOException(string.Join(Environment.NewLine, failed));
        }

        private static Panel TightRow(params Button[] items){
            foreach(var button in items){
                button.Padding=new Thickness(6,4,6,4);
                button.Margin=new Thickness(0,0,4,5);
                button.FontSize=12;
            }
            return Ui.Row(items);
        }

        private UIElement TimePage()
        {
            timerLabel = Ui.Text("", 25, "Accent", true);
            stopwatchLabel = Ui.Text("", 25, "Mint", true);
            timerLabel.FontFamily=stopwatchLabel.FontFamily=(FontFamily)Application.Current.FindResource("DigitFont");
            var duration = timerEntry = Ui.Entry(timerInput ?? settings.TimerMinutes.ToString("00") + ":00", L.T("timer.duration"), 82);
            duration.TextChanged += (s, e) => timerInput = duration.Text;
            var lapList = Ui.List(laps, L.T("stopwatch.laps"), 67);
            Func<int, string> after = minutes => DateTime.Now.AddMinutes(minutes).ToString("dd.MM.yyyy HH:mm",CultureInfo.InvariantCulture);
            var time = Ui.Entry(reminderDateInput ?? after(settings.ReminderMinutes), L.T("date.and.time"), 150);
            time.TextChanged += (s, e) => reminderDateInput = time.Text;
            var note = Ui.Entry(reminderDraft, L.T("reminder.text"));
            note.TextChanged += (s, e) =>
            {
                reminderDraft = note.Text;
                if (reminderDraft.Length > 0 && reminderDateInput == null) reminderDateInput = time.Text;
            };
            var repeatLabel=Ui.Text(repeatUnit==0?L.T("repeat"):L.T("every"),12,"Muted");
            repeatLabel.VerticalAlignment=VerticalAlignment.Center;
            var units=new ComboBox{ItemsSource=new[]{L.T("never"),L.T("minutes"),L.T("clock"),L.T("days"),L.T("weeks")},SelectedIndex=repeatUnit,Width=125};
            units.DropDownOpened+=(s,e)=>dialogDepth++;units.DropDownClosed+=(s,e)=>dialogDepth--;
            System.Windows.Automation.AutomationProperties.SetName(units,L.T("repeat.unit"));
            var count=Ui.Entry(repeatCount,L.T("repeat.interval"),64);
            count.MaxLength=4;count.IsEnabled=repeatUnit>0;
            count.TextChanged+=(s,e)=>repeatCount=count.Text;
            units.SelectionChanged+=(s,e)=>{repeatUnit=units.SelectedIndex;repeatLabel.Text=repeatUnit==0?L.T("repeat"):L.T("every");count.IsEnabled=repeatUnit>0;};
            note.MaxLength = 220;
            note.Tag = L.T("what.should.naro.remind.you.about");
            var reminders = Ui.List(data.Reminders.OrderBy(item => item.DueUtc), L.T("scheduled.reminders"), 95);
            reminderList = reminders;
            var timerCard = Ui.Card(Ui.Stack(Ui.Caption("\uE823",L.T("timer")), timerLabel,
                DurationPicker(duration),
                TightRow(timerAction = Ui.Button(L.T("start"), () => ToggleTimer(duration.Text), true),
                    Ui.Button(L.T("reset"), () => { data.TimerDueUtc = data.TimerRemainingTicks = 0; Changed(); RefreshLabels(); }))));
            var stopwatchCard = Ui.Card(Ui.Stack(Ui.Caption("\uE916",L.T("stopwatch")), stopwatchLabel,
                TightRow(watchAction = Ui.Button(L.T("start"), () => { if (stopwatch.IsRunning) stopwatch.Stop(); else stopwatch.Start(); RefreshLabels(); }, true),
                    Ui.Button(L.T("lap"), () =>
                    {
                        if (stopwatch.ElapsedTicks == 0 || !stopwatch.IsRunning) return;
                        laps.Insert(0, "#" + (laps.Count + 1) + "  ·  " + ClockText(stopwatch.Elapsed, true));
                        lapList.ItemsSource = laps.ToArray();
                    }),
                    Ui.Button(L.T("reset"), () => { stopwatch.Reset(); laps.Clear(); lapList.ItemsSource = laps.ToArray(); RefreshLabels(); })),
                lapList));
            stopwatchCard.Margin = new Thickness(6, 0, 0, 9);
            return Ui.Stack(Ui.Tiles(2, timerCard, stopwatchCard),
                Ui.Card(Ui.Stack(Ui.Caption("\uEA8F",L.T("new.reminder")), DatePickerRow(time), Ui.Row(
                        Ui.Button(L.T("15.min"), () => time.Text = after(15)), Ui.Button(L.T("1.hr"), () => time.Text = after(60)),
                        Ui.Button(L.T("tomorrow"), () => time.Text = after(1440))),
                    Ui.Row(repeatLabel,count,units),
                    note,
                    Ui.Row(Ui.Button(L.T("add"), () =>
                    {
                        DateTime date;
                        if (!DateTime.TryParseExact(time.Text.Trim(), "dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeLocal, out date) || date <= DateTime.Now || string.IsNullOrWhiteSpace(note.Text))
                        {
                            SetStatus(L.T("choose.a.future.date.and.enter")); return;
                        }
                        int interval=0;
                        if(repeatUnit>0 && (!int.TryParse(repeatCount,out interval) || interval<1 || interval>9999)){
                            SetStatus(L.T("enter.a.repeat.interval.from.1"));count.Focus();return;
                        }
                        data.Reminders.Add(new Reminder { RepeatMinutes=interval*new[]{0,1,60,1440,10080}[repeatUnit], DueUtc = date.ToUniversalTime().Ticks, Text = note.Text.Trim() });
                        Changed(); SaveWorkspace(); reminders.ItemsSource = data.Reminders.OrderBy(item => item.DueUtc).ToArray();
                        units.SelectedIndex=0;count.Text="1";note.Clear(); time.Text = after(settings.ReminderMinutes); reminderDateInput = null; SetStatus(L.T("reminder.scheduled"));
                    }, true), Ui.ForSelection(reminders, Ui.Button(L.T("delete.selected"), () =>
                    {
                        var item = reminders.SelectedItem as Reminder;
                        if (item == null) return;
                        data.Reminders.Remove(item); Changed();
                        reminders.ItemsSource = data.Reminders.OrderBy(value => value.DueUtc).ToArray();
                    }))), reminders)));
        }

        private void ToggleTimer(string value)
        {
            if(data.TimerDueUtc>0 && data.TimerDueUtc<=DateTime.UtcNow.Ticks){Tick();return;}
            if (data.TimerDueUtc > DateTime.UtcNow.Ticks)
            {
                data.TimerRemainingTicks = Math.Max(0, data.TimerDueUtc - DateTime.UtcNow.Ticks);
                data.TimerDueUtc = 0;
            }
            else
            {
                TimeSpan span;
                if (data.TimerRemainingTicks > 0) span = TimeSpan.FromTicks(data.TimerRemainingTicks);
                else if (!ReadDuration(value, out span))
                {
                    SetStatus(L.T("enter.a.duration.between.1.second")); return;
                }
                data.TimerDueUtc = DateTime.UtcNow.Add(span).Ticks;
                data.TimerRemainingTicks = 0;
            }
            Changed(); SaveWorkspace(); RefreshLabels();
        }

        internal static bool ReadDuration(string value, out TimeSpan span)
        {
            span = TimeSpan.Zero;
            string[] parts = value.Trim().Split(':');
            int minutes, seconds = 0;
            if (parts.Length > 2 || !int.TryParse(parts[0], out minutes) || minutes < 0 || minutes > 1440 ||
                (parts.Length == 2 && (!int.TryParse(parts[1], out seconds) || seconds < 0 || seconds >= 60))) return false;
            span = TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(seconds);
            return span > TimeSpan.Zero && span <= TimeSpan.FromDays(1);
        }

        private UIElement SystemPage()
        {
            var sub = Ui.Sections(Ui.Button(L.T("controls"), () => Navigate("system", "controls"), systemPage == "controls"),
                Ui.Button(L.T("internet"), () => Navigate("system", "internet"), systemPage == "internet"),
                Ui.Button(L.T("events"), () => Navigate("system", "activity"), systemPage == "activity"));
            if (systemPage == "activity")
            {
                activityList = Ui.List(data.Activity, L.T("system.events"), 338);
                activityList.MinHeight=140;
                return Ui.Stack(sub,  activityList,
                    Ui.Row(Ui.Button(L.T("clear.log"), () =>
                    {
                        if (!Confirm(L.T("clear.the.event.log"))) return;
                        data.Activity.Clear(); Changed(); activityList.ItemsSource = data.Activity.ToArray();
                    })));
            }
            if (systemPage == "internet")
            {
                pingLabel = Ui.Text("", 16, "Accent", true);
                pingLabel.Margin=new Thickness(0,2,0,10);
                speedLabel = Ui.Text("", 16, "Mint", true);
                speedLabel.Margin=new Thickness(0,2,0,5);
                return Ui.Stack(sub, 
                    Ui.Card(Ui.Stack(Ui.Caption("\uE968",L.T("latency") + settings.PingHost), pingLabel,
                        Ui.Row(pingButton=Ui.Button(L.T("check"), async () => await TestNetwork(false), true)))),
                    Ui.Card(Ui.Stack(Ui.Caption("\uE774",L.T("speed")), speedLabel,
                        Ui.Hint(L.T("cloudflare.about.25.mb")),
                        Ui.Row(speedButton=Ui.Button(L.T("start.test"), async () => await TestNetwork(true), true)))));
            }
            vpnLabel = Ui.Text("", 12, "Muted");
            vpnLabel.Margin=new Thickness(0,0,0,7);
            bluetoothLabel = Ui.Text("", 12, "Muted");
            bluetoothLabel.Margin=new Thickness(0,0,0,7);
            layoutLabel = Ui.Text("", 12, "Accent", true);
            var vpnCard = Ui.Card(Ui.Stack(Ui.Caption("\uE83D",UseHapp() ? "Happ" : "VPN Windows"), vpnLabel,
                Ui.Row(vpnSwitch=Ui.Button(L.T("connect.vpn"), async () => {if(vpnFingerprint==null)await RefreshSystem();else await ChangeVpn();}, true),
                    Ui.IconButton("\uE713", L.T("open.vpn"), () => OpenPath(UseHapp() ? "happ://open" : "ms-settings:network-vpn")))));
            var bluetoothCard = Ui.Card(Ui.Stack(Ui.Caption("\uE702","Bluetooth"), bluetoothLabel,
                Ui.Row(radioSwitch=Ui.Button(L.T("turn.bluetooth.on"), async () => {if(bluetooth==BluetoothState.On || bluetooth==BluetoothState.Off)await ChangeBluetooth();else await RefreshSystem();}, true),
                    Ui.IconButton("\uE713", L.T("windows.bluetooth.settings"), () => OpenPath("ms-settings:bluetooth")))));
            bluetoothCard.Margin = new Thickness(6, 0, 0, 9);
            return Ui.Stack(sub,  Ui.Tiles(2, vpnCard, bluetoothCard),DesktopControls(),
                Ui.Card(Ui.Stack(Ui.Caption("\uE7E8",L.T("power.and.session")),
                    Ui.Row(Ui.Button(L.T("lock"), () => Power("lock", L.T("lock.this.computer"))),
                        Ui.Button(L.T("sleep"), () => Power("sleep", L.T("put.this.computer.to.sleep"))),
                        Ui.Button(L.T("restart"), () => Power("restart", L.T("restart.this.computer"))),
                        Ui.Button(L.T("shut.down"), () => Power("shutdown", L.T("shut.down.this.computer")))),
                    Ui.Row(Ui.Text(L.T("keyboard.layout.3"), 12, "Muted"), layoutLabel),
                    Ui.Hint(BatteryLabel()))), HardwareCard());
        }

        private static string BatteryLabel()
        {
            Forms.PowerStatus power = Forms.SystemInformation.PowerStatus;
            if ((power.BatteryChargeStatus & Forms.BatteryChargeStatus.NoSystemBattery) != 0 ||
                power.BatteryChargeStatus == Forms.BatteryChargeStatus.Unknown) return L.T("ac.power");
            return string.Format(L.T("battery.0.0.1"), power.BatteryLifePercent * 100,
                power.PowerLineStatus == Forms.PowerLineStatus.Online ? L.T("plugged.in") : L.T("on.battery"));
        }
    }
}
