using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Naro
{
    public sealed class Settings
    {
        internal const string GroqApi = "https://api.groq.com/openai/v1";
        internal const string GroqModel = "whisper-large-v3-turbo";
        public bool LocalSpeech {get;set;}
        public string LocalModel {get;set;}
        public bool ShowRecordingPanel {get;set;}
        public bool SkipConfirmations {get;set;}
        public bool AskTranscriptOptions {get;set;}
        public int TranscriptFormat {get;set;}
        public int TranslationDirection {get;set;}
        public string OllamaModel {get;set;}
        public bool UseOllama {get;set;}
        public bool LocalTranslation {get;set;}
        public bool AllowMyMemory {get;set;}
        public bool ShowSpectrum {get;set;}
        public string RecorderFolder {get;set;}
        public string VideoFolder {get;set;}
        public string ShotFolder {get;set;}
        public string DictationFolder {get;set;}
        public bool RecordAudio {get;set;}
        public int SoundSource {get;set;}
        public string SoundOutput {get;set;}
        public string SoundInput {get;set;}
        public int LanMode {get;set;}
        public string ProtectedLanPin {get;set;}
        [ScriptIgnore] public string LanPin {
            get {
                if(string.IsNullOrEmpty(ProtectedLanPin))return "";
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ProtectedLanPin),null,DataProtectionScope.CurrentUser));
            }
            set {ProtectedLanPin=string.IsNullOrEmpty(value)?null:Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value),null,DataProtectionScope.CurrentUser));}
        }
        public string ClockImage { get; set; }
        public bool FollowArtwork { get; set; }
        public string Accent { get; set; }
        public int Width { get; set; }
        public string PanelScreen { get; set; }
        public string CaptureScreen { get; set; }
        public bool Hover { get; set; }
        public bool Animate { get; set; }
        public bool SoftwarePanel {get;set;}
        public bool StartWithWindows { get; set; }
        public string InterfaceLanguage { get; set; }
        public string VpnClient { get; set; }
        public int CrownSize { get; set; }
        public bool SmoothCrown { get; set; }
        public string CrownWidget { get; set; }
        public int Zoom { get; set; }
        public int MotionMs { get; set; }
        public int HoverDelay { get; set; }
        public int CloseDelay { get; set; }
        public bool NoticeCat { get; set; }
        public bool NotifyVpn { get; set; }
        public int NoticeSeconds { get; set; }
        public int ShotDelay { get; set; }
        public int TimerMinutes { get; set; }
        public int ReminderMinutes { get; set; }
        public int EditorSize { get; set; }
        public bool AutoHide { get; set; }
        public bool HideFullscreen { get; set; }
        public bool HideRecording { get; set; }
        public bool IdleMotion { get; set; }
        public bool FollowPointer { get; set; }
        public bool Quiet { get; set; }
        public bool ShowWeather { get; set; }
        public bool TrackImages { get; set; }
        public bool TrackFiles { get; set; }
        public bool CloseAfterCopy { get; set; }
        public bool SaveShots { get; set; }
        public bool CopyShots { get; set; }
        public bool RecordCursor { get; set; }
        public bool WrapText { get; set; }
        public bool Clipboard { get; set; }
        public int HistoryLimit { get; set; }
        public bool NotifyDownloads { get; set; }
        public bool DisableUpdates {get;set;}
        public bool NotifyLayout { get; set; }
        public int[] Tones { get; set; }
        public bool GeoVpn { get; set; }
        public bool HideRest { get; set; }
        public bool NotifyDevice { get; set; }
        public bool NotifyPower { get; set; }
        public bool CatSound { get; set; }
        public bool NotificationSound { get; set; }
        public bool Telemetry { get; set; }
        public bool RemoveAfterDrag { get; set; }
        public string City { get; set; }
        public string Vpn { get; set; }
        public string PingHost { get; set; }
        public string Output { get; set; }
        public string Format { get; set; }
        public int Quality { get; set; }
        public int Fps { get; set; }
        public int VideoWidth { get; set; }
        public string OcrLanguage { get; set; }
        public string VoiceLanguage { get; set; }
        public string VoiceModel { get; set; }
        public string ApiBase { get; set; }
        public string ProtectedKey { get; set; }
        public Dictionary<string, string> Hotkeys { get; set; }

        public Dictionary<string,PingZone> PingZones {get;set;}
        public int MeterVersion {get;set;}
        public bool CsTelemetry {get;set;}
        public HudLayout Layout {get;set;}
        public Dictionary<string,HudLayout> AppLayouts {get;set;}
        public Dictionary<string,string> HudSensors {get;set;}
        public bool HudEnabled {get;set;}
        public bool HudRow {get;set;}
        public bool HudGame {get;set;}
        public int HudSize {get;set;}
        public int HudMask {get;set;}
        public Settings()
        {
            Accent = "#BAAAFF";
            Width = 566;
            VpnClient = "Авто";
            CrownSize = 100;
            CrownWidget = "Кот";
            Zoom = 86;
            PingZones=new Dictionary<string,PingZone>();HudSize=14;HudMask=31;CsTelemetry=HudGame=true;
            MotionMs = 270;
            HoverDelay = 200;
            CloseDelay = 700;
            AutoHide = IdleMotion = FollowPointer = ShowWeather = TrackImages = TrackFiles = true;
            SaveShots = CopyShots = RecordCursor = WrapText = true;
            NoticeSeconds = TimerMinutes = 5;
            EditorSize = 14;
            ReminderMinutes = 15;
            CatSound = NotifyDownloads = NotifyVpn = Hover = Animate = Clipboard = GeoVpn = NotifyDevice = NotifyPower = NotificationSound = Telemetry = true;
            HistoryLimit = 50;
            City = "Москва";
            PingHost = "1.1.1.1";
            Quality=1;
            Format=ScreenRecorder.EncoderPath()!=null ? "MP4" : "AVI";
            Fps = 30;
            VideoWidth = 1920;
            OcrLanguage = "";
            VoiceLanguage = "ru";
            LocalModel = "base";
            AskTranscriptOptions=true;
            VoiceModel = GroqModel;
            ApiBase = GroqApi;
            Hotkeys = DefaultHotkeys();
        }

        public static Dictionary<string, string> DefaultHotkeys()
        {
            return new Dictionary<string, string>
            {
                { "panel", "Ctrl+Alt+Space" },
                { "shot", "Ctrl+Alt+S" }, { "shotFull", "Ctrl+Alt+Shift+S" },
                { "video", "Ctrl+Alt+R" }, { "videoArea", "Ctrl+Alt+Shift+R" },
                { "voice", "Ctrl+Alt+D" }, { "ocr", "Ctrl+Alt+T" }, { "qr", "Ctrl+Alt+Q" },
                { "clipboard", "Ctrl+Alt+V" }, { "shelf", "Ctrl+Alt+F" }, { "search", "Alt+Space" }, { "gameping", "Ctrl+Alt+P" },
                {"color",""},{"ruler",""},{"top",""},{"translate",""},{"previewFile","Ctrl+Alt+Shift+P"}
            };
        }

        internal void UpgradeCaptureFolders()
        {
            // A missing value belongs to a pre-1.2 profile. An explicit empty field means inherit.
            if(ShotFolder!=null || string.IsNullOrWhiteSpace(Output))return;
            string desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if(string.Equals(Output.TrimEnd('\\','/'),desktop.TrimEnd('\\','/'),StringComparison.OrdinalIgnoreCase))
                ShotFolder=Store.MediaFolder(new Settings());
        }

        internal void CompleteHotkeys()
        {
            if (Hotkeys == null) Hotkeys = DefaultHotkeys();
            var used = new HashSet<ulong>();
            uint mods, code;
            foreach (string value in Hotkeys.Values)
                if (Platform.ParseHotkey(value, out mods, out code) && code != 0)
                    used.Add(((ulong)mods << 32) | code);
            foreach (var item in DefaultHotkeys())
                if (!Hotkeys.ContainsKey(item.Key) && Platform.ParseHotkey(item.Value, out mods, out code))
                    Hotkeys[item.Key] = used.Add(((ulong)mods << 32) | code) ? item.Value : "";
        }

        public string ReadKey()
        {
            if (string.IsNullOrEmpty(ProtectedKey)) return "";
            try
            {
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ProtectedKey), null, DataProtectionScope.CurrentUser));
            }
            catch (CryptographicException) { return ""; }
            catch (FormatException) { return ""; }
        }

        public void SetKey(string value)
        {
            ProtectedKey = string.IsNullOrWhiteSpace(value)
                ? null
                : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value.Trim()), null, DataProtectionScope.CurrentUser));
        }
    }

    public sealed class Note : INotifyPropertyChanged
    {
        private string title;
        public string Title
        {
            get { return title; }
            set
            {
                if (title == value) return;
                title = value;
                var changed = PropertyChanged;
                if (changed != null)
                {
                    changed(this, new PropertyChangedEventArgs("Title"));
                    changed(this, new PropertyChangedEventArgs("DisplayTitle"));
                }
            }
        }
        public bool Pinned { get; set; }
        private string text;
        public string Text
        {
            get { return text; }
            set
            {
                if (text == value) return;
                text = value;
                var changed = PropertyChanged;
                if (changed != null && string.IsNullOrWhiteSpace(Title))
                    changed(this, new PropertyChangedEventArgs("DisplayTitle"));
            }
        }
        [ScriptIgnore]
        public string DisplayTitle
        {
            get
            {
                string label = Title;
                if (string.IsNullOrWhiteSpace(label) && !string.IsNullOrEmpty(Text))
                    label = Text.Substring(0, Math.Min(90, Text.Length)).Trim().Split('\r','\n')[0];
                return (Pinned ? "★  " : "") + (string.IsNullOrWhiteSpace(label) ? L.T("untitled") : label);
            }
        }
        public event PropertyChangedEventHandler PropertyChanged;
        public override string ToString() { return DisplayTitle; }
    }

    public sealed class Reminder
    {
        public string Text { get; set; }
        public long DueUtc { get; set; }
        public int RepeatMinutes {get;set;}
        public bool Advance(long now){
            if(RepeatMinutes<=0 || RepeatMinutes>100789920 || DueUtc<=0 || DueUtc>now)return false;
            long step=(long)RepeatMinutes*TimeSpan.TicksPerMinute;
            long jumps=(now-DueUtc)/step+1;
            if(jumps>(DateTime.MaxValue.Ticks-DueUtc)/step)return false;
            DueUtc+=jumps*step;return true;
        }
        private string RepeatLabel(){
            if(RepeatMinutes<=0)return "";
            foreach(int n in new[]{10080,1440,60,1})if(RepeatMinutes%n==0)
                return "  ↻ "+RepeatMinutes/n+(n==1?L.T("min"):n==60?L.T("hr"):n==1440?L.T("d"):L.T("wk"));
            return "";
        }
        public override string ToString()
        {
            return new DateTime(DueUtc, DateTimeKind.Utc).ToLocalTime().ToString(L.English ? "MMM d, yyyy  HH:mm" : "dd.MM.yyyy  HH:mm", L.Culture) + RepeatLabel() + "  ·  " + Text;
        }
    }

    public sealed class Clip
    {
        public string Kind { get; set; }
        public string Text { get; set; }
        public string ImageFile { get; set; }
        public string[] Files { get; set; }
        public DateTime At { get; set; }
        public bool Pinned { get; set; }
        public override string ToString()
        {
            string value = Kind == "image" ? L.T("image") : Kind == "files"
                ? string.Join(", ", (Files ?? new string[0]).Select(Path.GetFileName))
                : (Text ?? "").Replace("\r", " ").Replace("\n", " ");
            if (value.Length > 90) value = value.Substring(0, 90) + "…";
            return (Pinned ? "◆  " : "") + At.ToLocalTime().ToString("HH:mm") + "  ·  " + value;
        }
    }

    public sealed class ShelfItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public override string ToString() { return Name; }
    }

    public sealed class Activity
    {
        public string Text { get; set; }
        public DateTime At { get; set; }
        public override string ToString() { return At.ToLocalTime().ToString("HH:mm:ss") + "  ·  " + Text; }
    }

    public sealed class Workspace
    {
        public string Draft { get; set; }
        public int SelectedNote { get; set; }
        public List<Note> Notes { get; set; }
        public List<Reminder> Reminders { get; set; }
        public List<ShelfItem> Shelf { get; set; }
        public List<Activity> Activity { get; set; }
        public long TimerDueUtc { get; set; }
        public long TimerRemainingTicks { get; set; }

        public Workspace()
        {
            Notes = new List<Note>();
            Reminders = new List<Reminder>();
            Shelf = new List<ShelfItem>();
            Activity = new List<Activity>();
        }
    }

    internal sealed class Store
    {
        public readonly string Root;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };

        public Store(string root)
        {
            Root = root;
            Directory.CreateDirectory(root);
        }

        public string FileAt(string name) { return Path.Combine(Root, name); }

        public string Folder(string name)
        {
            string path = FileAt(name);
            Directory.CreateDirectory(path);
            return path;
        }

        private readonly HashSet<string> damaged=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public bool Recovered {get;private set;}
        private static bool Valid(object value){
            if(value==null)return false;
            var state=value as Workspace;
            if(state!=null){
                if(state.Notes==null || state.Activity==null || state.Reminders==null || state.Shelf==null)return false;
                if(state.Notes.Exists(x=>x==null) || state.Activity.Exists(x=>x==null) ||
                    state.Reminders.Exists(x=>x==null || x.DueUtc<0 || x.DueUtc>DateTime.MaxValue.Ticks) ||
                    state.Shelf.Exists(x=>x==null || x.Id==null || string.IsNullOrEmpty(x.Name)))return false;
            }
            var clips=value as List<Clip>;
            if(clips!=null && clips.Exists(x=>x==null ||
                (x.Kind=="image"?string.IsNullOrEmpty(x.ImageFile):x.Kind=="files"? x.Files==null : x.Kind!="text" || x.Text==null)))return false;
            var options=value as Settings;
            if(options!=null && (options.Accent==null || options.ApiBase==null || options.VoiceModel==null))return false;
            return true;
        }

        public T Read<T>(string name) where T : new()
        {
            string file = FileAt(name);
            foreach (string candidate in new[] { file, file + ".bak" })
            {
                try
                {
                    if (File.Exists(candidate))
                    {
                        string contents = File.ReadAllText(candidate, Encoding.UTF8);
                        T result;
                        if (typeof(T) == typeof(Settings))
                        {
                            var properties = json.Deserialize<Dictionary<string, object>>(contents);
                            object language;
                            if (properties != null && properties.TryGetValue("InterfaceLanguage", out language) && !(language is string))
                                properties["InterfaceLanguage"] = "ru";
                            // Never pair a legacy key with a new default host.
                            if (properties != null && !properties.ContainsKey("ApiBase"))
                                properties.Remove("ProtectedKey");
                            result = properties == null ? default(T) : json.ConvertToType<T>(properties);
                        }
                        else result = json.Deserialize<T>(contents);
                        if (Valid(result)){
                            if(candidate!=file)Recovered=true;
                            return result;
                        }
                    }
                }
                catch (IOException) { }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (UnauthorizedAccessException) { }
                catch (FormatException) { }
                catch (OverflowException) { }
                if(candidate==file && File.Exists(file)){
                    damaged.Add(name);
                    Recovered=true;
                }
            }
            return new T();
        }

        public void Write<T>(string name, T value)
        {
            string file = FileAt(name);
            string temp = file + ".tmp";
            File.WriteAllText(temp, json.Serialize(value), new UTF8Encoding(false));
            if (File.Exists(file)) {
                string backup=damaged.Contains(name)?file+".damaged-"+Guid.NewGuid().ToString("N"):file+".bak";
                File.Replace(temp,file,backup,true);
            }
            else File.Move(temp, file);
            damaged.Remove(name);
        }

        internal static string MediaFolder(Settings settings,string specific=null)
        {
            if(!string.IsNullOrWhiteSpace(specific))return specific;
            return string.IsNullOrWhiteSpace(settings.Output)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"Naro") : settings.Output;
        }

        public string MediaPath(Settings settings, string prefix, string extension,string specific=null)
        {
            string folder = MediaFolder(settings,specific);
            if (!Path.IsPathRooted(folder)) throw new IOException(L.T("enter.the.full.path.to.the"));
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, prefix + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + extension);
        }
    }
}
