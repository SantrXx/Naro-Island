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
            public System.Windows.Shapes.Path Arc;
            public int Last = -2;

            public void Paint(double percent, bool animate)
            {
                int next = percent < 0 ? -1 : Math.Min(100, (int)Math.Round(percent));
                if (Last == next) return;
                int previous = Last;
                Last = next;
                Value.Text = next < 0 ? "—" : next + "%";
                double start = Arc.StrokeDashOffset;
                double end = RingLength * (1 - Math.Max(0, next) / 100.0);
                Arc.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty, null);
                Arc.StrokeDashOffset = end;
                Arc.Visibility = next <= 0 ? Visibility.Hidden : Visibility.Visible;
                if (animate && previous >= 0 && next > 0)
                    Arc.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty,
                        new System.Windows.Media.Animation.DoubleAnimation(start, end, TimeSpan.FromMilliseconds(320)) {
                            EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut },
                            FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop });
            }
            public const double RingLength = 2 * Math.PI * 14 / 3.5;
        }

        private void Render()
        {
            brightness=null; internet=themeButton=null;
            pingButton=speedButton=null;
            timerAction = watchAction = videoArea = openResult = copyResult = null;
            paintResult = null;
            workKeys = null;
            homeTimerAction = null;
            homeUpcomingLabel = null;
            recordCaption = null;
            clockHome = clipState = null; cover = null; playerCard=null;
            renderedWork = currentPage == "work" ? workPage : null;
            timerEntry = searchEntry = null;
            dropOnShelf=null;
            shelfList = recents = activityList = reminderList = null;
            resultBox = null;
            videoButton = voiceButton = voiceTrigger = null;
            weatherLabel = weatherTemp = weatherDetails = pingLabel = speedLabel = layoutLabel = vpnLabel =
                bluetoothLabel = timerLabel = stopwatchLabel = dateLabel = reminderPreview = null;

            monitors.Clear();
            MoveTab(true);
            tabs.Children.Clear();
            tabs.Children.Add(Ui.Tab("home", L.T("overview"), currentPage == "home", () => Navigate("home", null)));
            tabs.Children.Add(Ui.Tab("shot", L.T("capture"), currentPage == "capture", () => Navigate("capture", null)));
            tabs.Children.Add(Ui.Tab("work", L.T("workspace"), currentPage == "work", () => Navigate("work", null)));
            tabs.Children.Add(Ui.Tab("system", L.T("system"), currentPage == "system", () => Navigate("system", null)));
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

        private Border weatherIcon;
        private void UpdateWeatherIcon()
        {
            var key = weather==null || weather.Length<4 ? null : weather[3];
            if (key == (string)weatherIcon.Tag) return;
            weatherIcon.Tag=key;
            weatherIcon.Child=key==null ? null : Surface.Glyph(key,"KeyInk",24);
        }

        private UIElement WeatherCard()
        {
            weatherLabel = Single(settings.City ?? "",13,"Ink");
            weatherTemp = Single("— °C",23,"Ink");
            weatherDetails = Single("",12,"Muted");
            weatherDetails.Foreground=Ui.Brush("Pearl");
            weatherDetails.Margin=new Thickness(0,4,0,0);
            weatherDetails.TextAlignment=weatherLabel.TextAlignment=TextAlignment.Right;
            weatherLabel.VerticalAlignment=VerticalAlignment.Center;
            var refresh = Small("\uE72C", L.T("refresh.weather"), async () => await RefreshWeather());
            refresh.Margin=new Thickness(4,0,0,0);
            DockPanel.SetDock(refresh,Dock.Right);
            DockPanel.SetDock(weatherTemp,Dock.Right);
            weatherIcon=new Border { Margin=new Thickness(9,0,0,0), VerticalAlignment=VerticalAlignment.Center };
            weatherTemp.Margin=new Thickness(6,0,0,0);
            DockPanel.SetDock(weatherIcon,Dock.Right);
            var line=new DockPanel { Children={refresh,weatherTemp,weatherIcon,weatherLabel} };
            var card=Ui.Stack(line,weatherDetails);
            card.VerticalAlignment=VerticalAlignment.Center;
            card.Margin=new Thickness(0,3,7,0);
            if (!testMode && weather == null && !weatherPending && (DateTime.Now - lastWeather).TotalMinutes > 15)
                Dispatcher.BeginInvoke(new Action(async () => await RefreshWeather()));
            return card;
        }

        private static DockPanel CardTop(string icon, TextBlock caption, FrameworkElement action)
        {
            var row = new DockPanel();
            var glyph = Surface.Glyph(icon,"KeyInk",18);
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
            var labels = settings.Width<510
                ? new[]{L.T("usage.compact.cpu"),L.T("usage.compact.gpu"),L.T("usage.compact.ram")}
                : new[]{L.T("cpu"),L.T("gpu"),L.T("usage.memory")};
            foreach (string name in labels)
            {
                string tone="AccentInk";
                var value=Single("—",16,"Ink");
                var arc=new System.Windows.Shapes.Path { Stroke=Ui.Brush(tone), StrokeThickness=3.5,
                    Data = new EllipseGeometry(new Point(16,16), 14, 14),
                    StrokeDashArray = new DoubleCollection { MonitorView.RingLength, MonitorView.RingLength },
                    StrokeDashOffset = MonitorView.RingLength, StrokeDashCap = PenLineCap.Round,
                    RenderTransform = new RotateTransform(-90,16,16),
                    StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round };
                var ring=new Grid { Width=32, Height=32, Margin=new Thickness(0,0,9,0), ToolTip=L.T("current.usage"),
                    Children={new System.Windows.Shapes.Ellipse {Stroke=Ui.Brush(tone), Opacity=.18, StrokeThickness=3.5},arc} };
                var caption=Single(name,12,"Muted");
                var cell=new DockPanel { Margin=new Thickness(0,0,4,0), Children={ring,Ui.Stack(caption,value)} };
                monitors.Add(new MonitorView { Value=value, Arc=arc });
                grid.Children.Add(cell);
            }
            hudKey=Small("\uE9D9",L.T("fps.enable.access"),() => ToggleHud(true));
            PaintHudKey();
            DockPanel.SetDock(hudKey,Dock.Right);
            stack.Children.Add(new DockPanel{Children={hudKey,grid}});
            var hardwareCard=Ui.Card(stack,12);
            hardwareCard.Padding=new Thickness(14,8,8,8);
            return hardwareCard;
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
            videoButton = CaptureKey("video", L.T("record.full.screen"), true);
            videoArea = CaptureKey("videoArea", L.T("record.area"), false);
            voiceButton = Ui.Button(L.T("dictation"), async () => await ToggleVoice(), true);
            KeepDictationFocus(voiceButton);
            voiceButton.ToolTip = L.T("dictation") + "   " + KeyLabel("voice");
            var ocr = Ui.Button(L.T("text"),async()=>await RunCapture("ocr",false));
            ocr.ToolTip = L.T("text.from.area") + "   " + KeyLabel("ocr");
            var qr = Ui.Button(L.T("qr.code"),async()=>await RunCapture("qr",false));
            qr.ToolTip = L.T("ui.read.qr.code.and.open.link") + "   " + KeyLabel("qr");
            var recognition=Ui.Tiles(5,ocr,qr,Ui.Button(L.T("qr.make"),()=>QrWindow(null)),voiceButton,Ui.Button("WAV",async()=>await RetryVoice()));
            foreach(Button action in recognition.Children){
                action.Padding=new Thickness(2,5,2,5);
                action.Margin=new Thickness(2,0,2,6);
                if(settings.Width<500)action.FontSize=12;
            }
            string shotInfo = settings.SaveShots ? "PNG" : L.T("clipboard.3");
            if (settings.ShotDelay > 0) shotInfo += "  ·  " + L.T("capture.delay", settings.ShotDelay);
            return Ui.Stack(
                Ui.Tiles(2,
                    CaptureGroup("shot", L.T("snapshot"), shotInfo,
                        CaptureKey("shot", L.T("select.area"), true),
                        CaptureKey("shotFull", L.T("full.screen"), false)),
                    CaptureGroup("video", L.T("video"), settings.Format + "  ·  " + settings.Fps + " FPS", videoButton, videoArea)),
                RecordingOptions(),
                Ui.Card(Ui.Stack(Ui.Caption("ocr",L.T("recognition")),
                    recognition,
                    new TextBlock{Text=availability,TextWrapping=TextWrapping.Wrap,Foreground=Ui.Brush("Muted"),FontSize=12,Visibility=availability==""?Visibility.Collapsed:Visibility.Visible}),10),
                CaptureResults());
        }

        private UIElement WorkPage()
        {
            var sub = Ui.Sections(
                Ui.Button(L.T("notes"), () => Navigate("work", "notes"), workPage == "notes"),
                Ui.Button(L.T("editor"), () => Navigate("work", "edit"), workPage == "edit"),
                Ui.Button(L.T("clipboard.3"), () => Navigate("work", "clipboard"), workPage == "clipboard"),
                Ui.Button(L.T("shelf"), () => Navigate("work", "shelf"), workPage == "shelf"),
                Ui.Button(L.T("time"), () => Navigate("work", "time"), workPage == "time"),
                Ui.Button(L.T("tools"),()=>Navigate("work","tools"),workPage=="tools"));
            UIElement body;
            switch (workPage)
            {
                case "edit": body = EditorPage(); break;
                case "clipboard": body = ClipboardPage(); break;
                case "shelf": body = ShelfPage(); break;
                case "time": body = TimePage(); break;
                case "tools": body=ToolsPage();break;
                default: body = NotesPage(); break;
            }
            return Ui.Stack(sub, body);
        }

        private Action<KeyEventArgs> workKeys;

        private UIElement NotesPage()
        {
            var noteList = Ui.List(new Note[0], L.T("notes"), 88);
            noteList.DisplayMemberPath = "DisplayTitle";
            var filter = Ui.Entry("", L.T("notes.find"));
            filter.Tag = L.T("notes.find.hint");
            filter.Margin = new Thickness(0,0,0,7);
            var title = Ui.Entry("", L.T("note.title"));
            title.MaxLength = 180; title.Tag = L.T("title");
            var editor = Ui.Editor("", L.T("note.text"), 172);
            editor.Tag = L.T("start.writing");
            ConfigureEditor(editor);
            editor.MaxLength = 250000;
            bool updating = false;
            Note current = null;
            var toggle = ToolIcon("pin", L.T("notes.pin"), () => {});
            var stats = Single("", 11, "Muted");
            stats.Margin = new Thickness(9, 0, 0, 5);
            Action load = () =>
            {
                var note = (Note)noteList.SelectedItem;
                bool pinned = note != null && note.Pinned;
                toggle.IsEnabled = note != null;
                toggle.Content = Surface.Glyph(pinned ? "pinned" : "pin", pinned ? "AccentInk" : "Muted", 17);
                toggle.ToolTip = L.T(pinned ? "notes.unpin" : "notes.pin");
                System.Windows.Automation.AutomationProperties.SetName(toggle, (string)toggle.ToolTip);
                editor.IsEnabled = title.IsEnabled = note != null || string.IsNullOrWhiteSpace(filter.Text);
                if (note != current)
                {
                    current = note;
                    updating = true;
                    title.Text = note == null ? "" : note.Title ?? "";
                    editor.Text = note == null ? "" : note.Text ?? "";
                    title.CaretIndex = editor.CaretIndex = 0;
                    editor.ScrollToHome();
                    updating = false;
                }
                stats.Text = L.T("editor.characters", editor.Text.Length);
                int index = data.Notes.IndexOf(note);
                if (index >= 0 && data.SelectedNote != index) { data.SelectedNote = index; Changed(); }
            };
            Action<Note> refresh = preferred =>
            {
                string query = filter.Text.Trim();
                var items = data.Notes.Where(n => query.Length == 0 ||
                    (n.Title ?? "").IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                    (n.Text ?? "").IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0)
                    .OrderByDescending(n => n.Pinned).ToArray();
                updating = true;
                noteList.Tag = L.T(query.Length == 0 ? "start.with.a.title.or.note" : "no.matches");
                noteList.ItemsSource = items;
                noteList.SelectedItem = items.Contains(preferred) ? preferred : items.FirstOrDefault();
                if (noteList.SelectedItem != null) noteList.ScrollIntoView(noteList.SelectedItem);
                updating = false;
                load();
            };
            noteList.SelectionChanged += (s,e) => { if (!updating) load(); };
            filter.TextChanged += (s,e) => { if (!updating) refresh(current ?? data.Notes.ElementAtOrDefault(data.SelectedNote)); };
            filter.KeyDown += (s,e) =>
            {
                if (e.Key == Key.Escape && filter.Text.Length > 0) { filter.Clear(); e.Handled = true; }
                else if (e.Key == Key.Enter && current != null) { editor.Focus(); e.Handled = true; }
                else if (e.Key == Key.Down && current != null) { noteList.Focus(); e.Handled = true; }
            };
            toggle.Click += (s,e) =>
            {
                if (current == null) return;
                current.Pinned = !current.Pinned;
                refresh(current);
                Changed();
            };
            TextChangedEventHandler edit = (s,e) =>
            {
                if (updating) return;
                if (current == null)
                {
                    current = new Note();
                    data.Notes.Insert(0, current);
                    refresh(current);
                }
                current.Title = title.Text;
                current.Text = editor.Text;
                stats.Text = L.T("editor.characters", editor.Text.Length);
                Changed();
            };
            title.TextChanged += edit;
            editor.TextChanged += edit;
            refresh(data.Notes.ElementAtOrDefault(data.SelectedNote));
            Action create = () =>
            {
                var note = new Note { Title = L.T("new.note"), Text = "" };
                data.Notes.Insert(0, note);
                updating = true; filter.Clear(); updating = false;
                refresh(note);
                title.Focus(); title.SelectAll(); Changed();
            };
            var add = Ui.Primary(L.T("new.note"), create);
            add.ToolTip = L.T("new.note") + "   Ctrl+N";
            var delete = Ui.ForSelection(noteList, Ui.Button(L.T("delete"), () =>
            {
                if (current == null || !settings.SkipConfirmations && !Confirm(L.T("confirm.delete.note", current))) return;
                data.Notes.Remove(current);
                data.SelectedNote = 0;
                refresh(null);
                Changed();
            }));
            workKeys = e =>
            {
                if (Keyboard.Modifiers != ModifierKeys.Control) return;
                if (e.Key == Key.F) { filter.Focus(); filter.SelectAll(); e.Handled = true; }
                if (e.Key == Key.N) { create(); e.Handled = true; }
            };
            add.Margin=new Thickness(0,0,0,8);
            delete.Margin=new Thickness(0,0,8,8);
            toggle.Margin=new Thickness(0,0,7,8);
            var tools=new DockPanel();
            foreach (var b in new[] { add, delete, toggle })
            {
                DockPanel.SetDock(b, Dock.Right);
                tools.Children.Add(b);
            }
            var heading=Ui.Caption("notes", L.T("notes"));
            heading.VerticalAlignment=VerticalAlignment.Center;
            tools.Children.Add(heading);
            title.FontSize=17;
            title.FontWeight=FontWeights.SemiBold;
            title.Margin=editor.Margin=new Thickness(0);
            title.MinHeight=40;
            title.Background=editor.Background=Brushes.Transparent;
            title.Style=editor.Style=(Style)Application.Current.FindResource("NoteField");
            var line=new Border { Height=1, Background=Ui.Brush("Edge"), Margin=new Thickness(9,2,9,3) };
            return Ui.Stack(tools,filter,noteList,Ui.Card(Ui.Stack(title,line,editor,stats),6));
        }

        internal static string ReadEditorFile(string path){
            string value;
            try{value=File.ReadAllText(path,new System.Text.UTF8Encoding(false,true));}
            catch(System.Text.DecoderFallbackException){value=File.ReadAllText(path,System.Text.Encoding.GetEncoding(1251));}
            if(value.IndexOf('\0')!=-1)throw new IOException(L.T("choose.a.text.file"));
            return value;
        }
        internal static int CountWords(string text)
        {
            int words = 0;
            bool inside = false;
            foreach (char c in text)
            {
                if (char.IsLetterOrDigit(c)) { if (!inside) words++; inside = true; }
                else if (c != '-' && c != '\'' && c != '’') inside = false;
            }
            return words;
        }

        private static Geometry MatchBounds(TextBox editor)
        {
            if (editor.SelectionLength == 0 || editor.LineCount <= 0) return null;
            int start = editor.SelectionStart, end = start + editor.SelectionLength;
            int first = editor.GetLineIndexFromCharacterIndex(start);
            int last = editor.GetLineIndexFromCharacterIndex(end - 1);
            int visibleEnd = editor.GetLastVisibleLineIndex();
            if (visibleEnd >= 0) last = Math.Min(last, visibleEnd);
            first = Math.Max(first, editor.GetFirstVisibleLineIndex());
            if (first < 0 || first > last) return null;
            var geometry = new GeometryGroup();
            for (int line = first; line <= last; line++)
            {
                int begin = editor.GetCharacterIndexFromLineIndex(line);
                int left = Math.Max(start, begin), right = Math.Min(end, begin + editor.GetLineLength(line));
                if (right <= left) continue;
                var a = editor.GetRectFromCharacterIndex(left, false);
                var b = editor.GetRectFromCharacterIndex(right - 1, true);
                if (a.IsEmpty || b.IsEmpty) continue;
                var rect = new Rect(a.TopLeft, b.BottomRight);
                rect.Inflate(1, 0);
                geometry.Children.Add(new RectangleGeometry(rect, 3, 3));
            }
            geometry.Freeze();
            return geometry;
        }

        private UIElement EditorPage()
        {
            var editor = Ui.Editor(data.Draft, L.T("draft"), 342);
            editor.Background=Ui.Brush("Card");
            editor.Padding=new Thickness(13,10,13,10);
            editor.Margin=new Thickness(0);
            editor.IsInactiveSelectionHighlightEnabled = true;
            var marker = new System.Windows.Shapes.Path { IsHitTestVisible = false, Fill = Ui.Brush("AccentInk"),
                Opacity = .38, Stretch = Stretch.None };
            var document = new Grid { Margin = new Thickness(0,4,0,9), ClipToBounds = true, Children = {editor, marker} };
            ConfigureEditor(editor);
            editor.MaxLength = 500000;
            var count = Ui.Hint("");
            var selected = Ui.Hint("");
            var find = Ui.Entry("", L.T("editor.find"));
            find.Tag = L.T("editor.find");
            find.Margin = new Thickness(0);
            var position = Single("", 11, "Muted");
            position.Margin = new Thickness(8,0,6,0);
            position.VerticalAlignment = VerticalAlignment.Center;
            var hits = new List<int>();
            int index = -1;
            var bar = new DockPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0,0,0,4) };
            Action highlight = () =>
            {
                marker.Data = bar.Visibility == Visibility.Visible && !editor.IsKeyboardFocused && index >= 0 &&
                    editor.SelectionStart == hits[index] && editor.SelectionLength == find.Text.Length ? MatchBounds(editor) : null;
            };
            editor.IsKeyboardFocusedChanged += (s,e) => highlight();
            editor.Loaded += (s,e) => highlight();
            editor.SizeChanged += (s,e) => highlight();
            editor.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s,e) => highlight()));
            Action show = () =>
            {
                position.Text = find.Text.Length == 0 ? "" : index < 0 ? L.T("no.matches") :
                    L.T("editor.matches", index + 1, hits.Count);
                if (index < 0) { marker.Data = null; return; }
                editor.Select(hits[index], find.Text.Length);
                int line = editor.GetLineIndexFromCharacterIndex(hits[index]);
                if (line >= 0) editor.ScrollToLine(line);
                editor.Dispatcher.BeginInvoke(highlight, System.Windows.Threading.DispatcherPriority.Loaded);
            };
            Action<int> step = direction =>
            {
                if (hits.Count == 0) return;
                index = index < 0 && direction < 0 ? hits.Count - 1 : (index + direction + hits.Count) % hits.Count;
                show();
            };
            var back = ToolIcon("chevron", L.T("editor.prev") + "   Shift+F3", () => step(-1), true);
            var next = ToolIcon("chevron", L.T("editor.next") + "   F3", () => step(1));
            Action rebuild = () =>
            {
                hits.Clear();
                string term = find.Text, text = editor.Text;
                if (term.Length > 0)
                    for (int i = 0; (i = text.IndexOf(term, i, StringComparison.OrdinalIgnoreCase)) >= 0; i += term.Length)
                        hits.Add(i);
                index = -1;
                back.IsEnabled = next.IsEnabled = hits.Count > 0;
            };
            find.TextChanged += (s,e) =>
            {
                rebuild();
                if (hits.Count > 0) index = 0;
                else editor.Select(editor.SelectionStart, 0);
                show();
            };
            Action close = () =>
            {
                marker.Data = null;
                bar.Visibility = Visibility.Collapsed;
                editor.Height = 342;
                editor.Focus();
            };
            var controls = new StackPanel { Orientation = Orientation.Horizontal,
                Children = {position, back, next, ToolIcon("close", L.T("close.search"), close)} };
            DockPanel.SetDock(controls, Dock.Right);
            bar.Children.Add(controls);
            bar.Children.Add(find);
            Action search = () =>
            {
                if (!editor.IsKeyboardFocused) editor.Focus();
                if (!bar.IsVisible) AnimateArrival(bar, 0, -4);
                bar.Visibility = Visibility.Visible;
                editor.Height = 306;
                if (editor.SelectionLength > 0 && editor.SelectionLength <= 180 && !editor.SelectedText.Contains("\n"))
                    find.Text = editor.SelectedText;
                else { rebuild(); if (hits.Count > 0) index = 0; show(); }
                bar.UpdateLayout();
                find.Focus(); find.SelectAll();
            };
            Action update = () => count.Text = L.T("editor.stats", CountWords(editor.Text), editor.Text.Length);
            editor.SelectionChanged += (s,e) => selected.Text = editor.SelectionLength == 0 ? "" : L.T("editor.selected", editor.SelectionLength);
            editor.TextChanged += (s,e) =>
            {
                data.Draft = editor.Text;
                update();
                if (bar.IsVisible) { rebuild(); marker.Data = null; position.Text = hits.Count.ToString(); }
                Changed();
            };
            update();
            Action open = () =>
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
            };
            Action export = () =>
            {
                var dialog = new SaveFileDialog { Filter = L.T("utf.8.text.txt"), FileName = "naro.txt" };
                if (Choose(dialog)) Safe(L.T("editor"), () => File.WriteAllText(dialog.FileName, editor.Text, new System.Text.UTF8Encoding(false)));
            };
            workKeys = e =>
            {
                var mods = Keyboard.Modifiers;
                if (mods == ModifierKeys.Control && e.Key == Key.F) search();
                else if (mods == ModifierKeys.Control && e.Key == Key.S) export();
                else if (mods == ModifierKeys.Control && e.Key == Key.O) open();
                else if (e.Key == Key.Escape && bar.IsVisible) close();
                else if ((e.Key == Key.F3 || (e.Key == Key.Enter && find.IsKeyboardFocused)) &&
                    (mods == ModifierKeys.None || mods == ModifierKeys.Shift))
                {
                    if (!bar.IsVisible) search();
                    else step(mods == ModifierKeys.Shift ? -1 : 1);
                }
                else return;
                e.Handled = true;
            };
            var findButton = ToolIcon("search", L.T("editor.find") + "   Ctrl+F", search);
            DockPanel.SetDock(findButton, Dock.Right);
            DockPanel.SetDock(selected, Dock.Right);
            var openButton = Ui.Button(L.T("open.txt"), open);
            openButton.ToolTip = L.T("open.txt") + "   Ctrl+O";
            var saveButton = Ui.Primary(L.T("save.txt"), export);
            saveButton.ToolTip = L.T("save.txt") + "   Ctrl+S";
            var copy = Ui.Button(L.T("copy"), async () => await CopyText(editor.SelectionLength > 0 ? editor.SelectedText : editor.Text));
            return Ui.Stack(new DockPanel { Children = {findButton, Ui.Row(openButton, saveButton, copy)} },
                bar, document, new DockPanel { Children = {selected, count} });
        }

        private UIElement ClipboardPage()
        {
            var filter = searchEntry = Ui.Entry(clipFilter, L.T("search.clipboard.history"));
            workKeys = e =>
            {
                if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
                { filter.Focus(); filter.SelectAll(); e.Handled = true; }
                else if (e.Key == Key.Escape && filter.IsKeyboardFocused && filter.Text.Length > 0)
                { filter.Clear(); e.Handled = true; }
            };
            filter.Tag = L.T("find.an.entry");
            filter.TextChanged += (s, e) => { clipFilter = filter.Text; RefreshClips(recents.SelectedItem as Clip); };
            clipState = Ui.Hint("");
            clipState.Margin=new Thickness(5,16,5,21);
            recents = Ui.List(new Clip[0], L.T("clipboard.history"), 136);
            var more=Ui.Button(L.T("files.more"),ClipActions);
            var translate=Ui.Button(L.T("win.translate"),()=>TranslationWindow(((Clip)recents.SelectedItem).Text));
            translate.Visibility=Visibility.Collapsed;
            var makeQr=Ui.Button(L.T("qr.make"),()=>QrWindow(((Clip)recents.SelectedItem).Text));
            var preview = Ui.Editor("", L.T("clipboard.preview"), 95);
            preview.IsReadOnly = true;
            preview.Visibility = Visibility.Collapsed;
            var image = new Image { Height = 95, Stretch = Stretch.Uniform, Visibility = Visibility.Collapsed };
            recents.SelectionChanged += (s, e) =>
            {
                var item = recents == null ? null : recents.SelectedItem as Clip;
                translate.Visibility=makeQr.Visibility=item!=null && item.Text!=null?Visibility.Visible:Visibility.Collapsed;
                more.Visibility=item!=null && (item.Files!=null || item.Kind=="image") ? Visibility.Visible : Visibility.Collapsed;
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
                Ui.Card(Ui.Stack(Ui.Caption("clipboard",L.T("clipboard.history")),filter,clipState,recents,preview,image,
                    Ui.Hint(settings.Clipboard ? L.T("enter.to.copy") : L.T("clipboard.history.is.paused.in.settings")))),
                Ui.Row(Ui.ForSelection(recents, Ui.Button(L.T("copy"), copy, true)),
                    more,makeQr,translate,
                    Ui.ForSelection(recents, Ui.Button(L.T("pin.or.unpin"), () => ChangeClip("pin"))),
                    Ui.ForSelection(recents, Ui.Button(L.T("delete"), () => ChangeClip("remove"))),
                    Ui.Button(L.T("clear"), () =>
                    {
                        if (!settings.SkipConfirmations && !Confirm(L.T("clear.clipboard.history.including.pinned.entries"))) return;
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

        private async void AddFilesToShelf(string[] paths)
            {
                if (shelfBusy) { Tell(L.T("file.shelf"), L.T("files.busy"), true); return; }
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
            }

        private UIElement ShelfPage(bool compact = false)
        {
            var list = shelfList = Ui.List(data.Shelf.ToArray(), L.T("files.on.the.shelf"), compact ? 48 : 226);
            list.SelectionMode = SelectionMode.Extended;
            if(!compact)list.MinHeight=145;
            var header=new DockPanel();
            var drop = Ui.Card(Ui.Stack(header,Ui.Hint(L.T("the.shelf.holds.a.separate.copy"))));
            dropOnShelf=payload=>{
                if(shelfDragging || shelfBusy || payload==null)return;
                var paths=payload.GetData(DataFormats.FileDrop) as string[];
                if(paths!=null && paths.Length>0)AddFilesToShelf(paths);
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
            ListBoxItem pressed=null;
            bool deferSelection=false;
            list.PreviewMouseLeftButtonDown += (s, e) => {
                pressed=ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) as ListBoxItem;
                start=e.GetPosition(list);
                deferSelection=KeepShelfSelection(list,pressed,Keyboard.Modifiers);
                if(deferSelection){list.Focus();e.Handled=true;}
            };
            list.PreviewMouseLeftButtonUp += (s,e)=>{
                if(pressed!=null && deferSelection && pressed.IsMouseOver){
                    var clicked=pressed.DataContext;
                    list.UnselectAll();
                    list.SelectedItem=clicked;
                    e.Handled=true;
                }
                pressed=null;
            };
            list.PreviewMouseMove += (s, e) =>
            {
                if (pressed==null || !pressed.IsSelected || e.LeftButton != MouseButtonState.Pressed || shelfBusy || shelfDragging || (e.GetPosition(list) - start).Length < 6) return;
                var items = list.SelectedItems.Cast<ShelfItem>().ToArray();
                if (items.Length == 0) return;
                pressed=null;
                Safe(L.T("file.shelf"), () =>
                {
                    shelfDragging = true;
                    yieldToShell=true;Topmost=false;
                    dialogDepth++;
                    try
                    {
                        var payload = ShelfPayload(items);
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
            Func<string[]> selection=()=>list.SelectedItems.Cast<ShelfItem>().Select(shelf.PathOf).ToArray();
            Action more=()=>Safe(L.T("file.shelf"),()=>FileMenu(list,selection()));
            Action send=()=>Safe(L.T("file.shelf"),()=>FileMenu(list,selection(),null,true));
            var arrow=Ui.ForSelection(list,Small("\uE724",L.T("files.send"),send));
            arrow.Content=Ui.Text("↗",18,"AccentInk",true);
            Action showPreview=()=>{
                if(list.SelectedItems.Count==0)ChoosePreview();
                else if(list.SelectedItems.Count==1)PreviewFile(selection().Single());
            };
            var preview=Ui.Button(L.T("files.preview"),showPreview);
            preview.MinHeight=26;preview.Padding=new Thickness(10,2,10,2);
            preview.ToolTip=L.T("files.space");
            preview.IsEnabled=list.SelectedItems.Count<=1;
            list.SelectionChanged+=(sender,args)=>preview.IsEnabled=list.SelectedItems.Count<=1;
            var extra=Ui.ForSelection(list,Small("\uE712",L.T("files.more"),more));
            list.PreviewMouseRightButtonDown+=(s,e)=>{
                var row=ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) as ListBoxItem;
                if(row==null)return;
                if(!row.IsSelected)list.SelectedItem=row.DataContext;
                e.Handled=true;
            };
            list.MouseRightButtonUp+=(s,e)=>{e.Handled=true;more();};
            list.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.C && Keyboard.Modifiers==ModifierKeys.Control && list.SelectedItems.Count>0){
                    e.Handled=true;
                    var files=new System.Collections.Specialized.StringCollection();
                    files.AddRange(selection());
                    Safe(L.T("file.shelf"),()=>Clipboard.SetFileDropList(files));
                }
                if(e.Key==Key.Delete){e.Handled=true;remove();}
                if(e.Key==Key.Apps || (e.Key==Key.F10 && Keyboard.Modifiers==ModifierKeys.Shift)){e.Handled=true;more();}
                if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;send();}
                if(e.Key==Key.Space && Keyboard.Modifiers==ModifierKeys.None && list.SelectedItems.Count==1){
                    e.Handled=true;Safe(L.T("files.preview"),()=>PreviewFile(selection()[0]));
                }
            };
            if(compact){
                list.Tag=L.T("drop.files.here");
                var bar=new DockPanel();
                var open=Small("\uE72A",L.T("file.shelf"),()=>Navigate("work","shelf"));
                open.Content=Surface.Glyph("chevron","Muted",15);
                DockPanel.SetDock(open,Dock.Right); bar.Children.Add(open);
                var trash=Ui.ForSelection(list,Small("\uE74D",L.T("remove.from.shelf"),remove));
                trash.Visibility=Visibility.Hidden;
                list.SelectionChanged+=(s,e)=>trash.Visibility=trash.IsEnabled?Visibility.Visible:Visibility.Hidden;
                DockPanel.SetDock(trash,Dock.Right);bar.Children.Add(trash);
                foreach(var action in new[]{extra,arrow,preview}){
                    DockPanel.SetDock(action,Dock.Right);bar.Children.Add(action);
                    action.Visibility=action.IsEnabled?Visibility.Visible:Visibility.Collapsed;
                    list.SelectionChanged+=(sender,args)=>action.Visibility=action.IsEnabled?Visibility.Visible:Visibility.Collapsed;
                }
                var title=Single(L.T("file.shelf"),14,"Ink");
                title.VerticalAlignment=VerticalAlignment.Center;
                var icon=Surface.Glyph("folder","KeyInk",19);
                icon.Margin=new Thickness(6,0,8,0);
                bar.Children.Add(icon);
                bar.Children.Add(title);
                bar.Margin=new Thickness(0,0,0,5);
                DockPanel.SetDock(bar,Dock.Top);
                list.Margin=new Thickness(0,0,0,3);
                list.SetResourceReference(FrameworkElement.StyleProperty,"ShelfDrop");
                return new DockPanel { Children={bar,list} };
            }
            DockPanel.SetDock(preview,Dock.Right);
            preview.VerticalAlignment=VerticalAlignment.Center;
            preview.Margin=new Thickness(10,0,2,6);
            header.Children.Add(preview);
            header.Children.Add(Ui.Caption("folder",L.T("drop.files.or.folders.here")));
            return Ui.Stack(drop, list,
                Ui.Row(Ui.Primary(L.T("add.files"), () =>
                {
                    var dialog = new OpenFileDialog { Multiselect = true };
                    if (Choose(dialog)) AddFilesToShelf(dialog.FileNames);
                }), Ui.ForSelection(list, Ui.Button(L.T("open.2"), () =>
                {
                    var item = list.SelectedItem as ShelfItem;
                    if (item != null) Safe(L.T("file.shelf"), () => OpenPath(shelf.PathOf(item)));
                })), arrow, Ui.ForSelection(list,Ui.Button(L.T("files.more"),more)),
                Ui.ForSelection(list, Ui.Button(L.T("remove.from.shelf"),remove))));
        }

        private static bool KeepShelfSelection(ListBox list,ListBoxItem row,ModifierKeys modifiers)
        {
            return row!=null && row.IsSelected && list.SelectedItems.Count>1 && modifiers==ModifierKeys.None;
        }

        private DataObject ShelfPayload(ShelfItem[] items)
        {
            return new DataObject(DataFormats.FileDrop,items.Select(shelf.PathOf).ToArray());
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
            timerLabel = Ui.Text("", 25, "AccentInk", true);
            stopwatchLabel = Ui.Text("", 25, "KeyInk", true);
            timerLabel.FontSize=stopwatchLabel.FontSize=27;
            timerLabel.Margin=stopwatchLabel.Margin=new Thickness(0,-6,0,1);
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
            var extend = Ui.Button(L.T("timer.minute"), ExtendTimer);
            extend.ToolTip = L.T("timer.extend");
            var timerCard = Ui.Card(Ui.Stack(Ui.Caption("time",L.T("timer")), timerLabel,
                DurationPicker(duration),
                TightRow(timerAction = Ui.Button(L.T("start"), () => ToggleTimer(duration.Text), true),
                    extend,
                    Ui.Button(L.T("reset"), () => { data.TimerDueUtc = data.TimerRemainingTicks = 0; Changed(); RefreshLabels(); }))));
            var stopwatchCard = Ui.Card(Ui.Stack(Ui.Caption("watch",L.T("stopwatch")), stopwatchLabel,
                TightRow(watchAction = Ui.Button(L.T("start"), () => { if (stopwatch.IsRunning) stopwatch.Stop(); else stopwatch.Start(); RefreshLabels(); }, true),
                    Ui.Button(L.T("lap"), () =>
                    {
                        if (stopwatch.ElapsedTicks == 0 || !stopwatch.IsRunning) return;
                        laps.Insert(0, "#" + (laps.Count + 1) + "  ·  " + ClockText(stopwatch.Elapsed, true));
                        lapList.ItemsSource = laps.ToArray();
                    }),
                    Ui.Button(L.T("reset"), () => { stopwatch.Reset(); laps.Clear(); lapList.ItemsSource = laps.ToArray(); RefreshLabels(); })),
                lapList));
            var reminderCard = Ui.Card(Ui.Stack(Ui.Caption("bell",L.T("new.reminder")), Ui.Row(DatePickerRow(time), TightRow(
                        Ui.Button(L.T("15.min"), () => time.Text = after(15)), Ui.Button(L.T("1.hr"), () => time.Text = after(60)),
                        Ui.Button(L.T("tomorrow"), () => time.Text = after(1440)))),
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
                    }))), reminders));
            reminders.Margin=new Thickness(0);
            reminderCard.Margin=new Thickness(0);
            if(settings.Width<540)
            {
                timerCard.Padding=stopwatchCard.Padding=new Thickness(10,8,10,4);
                reminderCard.Padding=new Thickness(10,8,10,5);
            }
            return Ui.Stack(Ui.Tiles(2,timerCard,stopwatchCard),reminderCard);
        }

        private void ExtendTimer()
        {
            long now = DateTime.UtcNow.Ticks;
            if (data.TimerDueUtc != 0 && data.TimerDueUtc <= now) { Tick(); return; }
            TimeSpan input;
            long left = data.TimerDueUtc > 0 ? data.TimerDueUtc - now : data.TimerRemainingTicks;
            if (left == 0 && timerEntry == null) return;
            if (left == 0 && ReadDuration(timerEntry.Text, out input)) left = input.Ticks;
            long extended = Math.Min(TimeSpan.TicksPerDay, left + TimeSpan.TicksPerMinute);
            if (data.TimerDueUtc > 0) data.TimerDueUtc = now + extended;
            else if (data.TimerRemainingTicks > 0) data.TimerRemainingTicks = extended;
            else timerEntry.Text = (extended / TimeSpan.TicksPerMinute) + ":" + TimeSpan.FromTicks(extended).Seconds.ToString("00");
            Changed();
            RefreshLabels();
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
                        if (!settings.SkipConfirmations && !Confirm(L.T("clear.the.event.log"))) return;
                        data.Activity.Clear(); Changed(); activityList.ItemsSource = data.Activity.ToArray();
                    })));
            }
            if (systemPage == "internet")
            {
                pingLabel = Ui.Text("", 16, "AccentInk", true);
                pingLabel.Margin=new Thickness(0,2,0,10);
                speedLabel = Ui.Text("", 16, "KeyInk", true);
                speedLabel.Margin=new Thickness(0,2,0,5);
                return Ui.Stack(sub, 
                    Ui.Card(Ui.Stack(Ui.Caption("network",L.T("latency") + settings.PingHost), pingLabel,
                        Ui.Row(pingButton=Ui.Button(L.T("check"), async () => await TestNetwork(false), true)))),
                    Ui.Card(Ui.Stack(Ui.Caption("speed",L.T("speed")), speedLabel,
                        Ui.Hint(L.T("cloudflare.about.25.mb")),
                        Ui.Row(speedButton=Ui.Button(L.T("start.test"), async () => await TestNetwork(true), true)))));
            }
            vpnLabel = Ui.Text("", 12, "Muted");
            vpnLabel.Margin=new Thickness(0,0,0,7);
            bluetoothLabel = Ui.Text("", 12, "Muted");
            bluetoothLabel.Margin=new Thickness(0,0,0,7);
            layoutLabel = Ui.Text("", 12, "AccentInk", true);
            var vpnCard = Ui.Card(Ui.Stack(Ui.Caption("vpn",UseHapp() ? "Happ" : "VPN Windows"), vpnLabel,
                Ui.Row(vpnSwitch=Ui.Button(L.T("connect.vpn"), async () => {if(vpnFingerprint==null)await RefreshSystem();else await ChangeVpn();}, true),
                    Ui.IconButton("\uE713", L.T("open.vpn"), () => OpenPath(UseHapp() ? "happ://open" : "ms-settings:network-vpn")))));
            var bluetoothCard = Ui.Card(Ui.Stack(Ui.Caption("bt","Bluetooth"), bluetoothLabel,
                Ui.Row(radioSwitch=Ui.Button(L.T("turn.bluetooth.on"), async () => {if(bluetooth==BluetoothState.On || bluetooth==BluetoothState.Off)await ChangeBluetooth();else await RefreshSystem();}, true),
                    Ui.IconButton("\uE713", L.T("windows.bluetooth.settings"), () => OpenPath("ms-settings:bluetooth")))));
            bluetoothCard.Margin = new Thickness(6, 0, 0, 9);
            return Ui.Stack(sub,  Ui.Tiles(2, vpnCard, bluetoothCard),DesktopControls(),
                Ui.Card(Ui.Stack(Ui.Caption("power",L.T("power.and.session")),
                    PowerButtons(Ui.Button(L.T("lock"), () => Power("lock", L.T("lock.this.computer"))),
                        Ui.Button(L.T("sleep"), () => Power("sleep", L.T("put.this.computer.to.sleep"))),
                        Ui.Button(L.T("restart"), () => Power("restart", L.T("restart.this.computer"))),
                        Ui.Button(L.T("shut.down"), () => Power("shutdown", L.T("shut.down.this.computer")))),
                    Ui.Row(Ui.Text(L.T("keyboard.layout.3"), 12, "Muted"), layoutLabel),
                    Ui.Hint(BatteryLabel()))), HardwareCard());
        }

        private static UIElement PowerButtons(params Button[] buttons)
        {
            foreach(var button in buttons)
            {
                button.Padding=new Thickness(3,5,3,5);
                button.Content=new Viewbox { StretchDirection=StretchDirection.DownOnly, Child=Single((string)button.Content,12,"Ink") };
            }
            return Ui.Tiles(4,buttons);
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
