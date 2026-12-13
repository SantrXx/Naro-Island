using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Naro
{
    internal sealed partial class NetworkServices : IDisposable
    {
        static NetworkServices()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        }

        private readonly HttpClient http;

        public NetworkServices(HttpMessageHandler handler = null)
        {
            http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(35) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Naro/2.0");
        }

        private static Dictionary<string, object> Json(string text)
        {
            try{
                var result=new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(text);
                if(result!=null)return result;
            }catch(ArgumentException){}catch(InvalidOperationException){}
            throw new InvalidDataException(L.T("the.service.returned.an.invalid.response"));
        }

        public static Uri TranscriptionUri(string value)
        {
            Uri uri;
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri) || uri.Scheme != "https" ||
                !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                throw new ArgumentException(L.T("enter.an.https.api.url.with"));
            return new Uri(uri.AbsoluteUri.TrimEnd('/') + "/audio/transcriptions");
        }

        public async Task<string> Transcribe(string wav, Settings settings)
        {
            string key = settings.ReadKey();
            if (string.IsNullOrWhiteSpace(key))
                throw new InvalidOperationException(L.T("add.an.api.key.in.dictation"));
            Uri uri = TranscriptionUri(settings.ApiBase);
            using (var request = new HttpRequestMessage(HttpMethod.Post, uri))
            using (var multipart = new MultipartFormDataContent())
            using (var audio = new StreamContent(File.OpenRead(wav)))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                audio.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
                multipart.Add(audio, "file", Path.GetFileName(wav));
                multipart.Add(new StringContent(settings.VoiceModel), "model");
                multipart.Add(new StringContent("json"), "response_format");
                if (!string.IsNullOrWhiteSpace(settings.VoiceLanguage))
                    multipart.Add(new StringContent(settings.VoiceLanguage), "language");
                request.Content = multipart;
                using (HttpResponseMessage response = await http.SendAsync(request))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        string hint = (int)response.StatusCode == 401 ? L.T("check.your.api.key") :
                            (int)response.StatusCode == 429 ? L.T("check.your.api.limits.and.balance") : "";
                        throw new InvalidOperationException(L.T("transcription.http", (int)response.StatusCode, hint));
                    }
                    object text;
                    if (Json(await response.Content.ReadAsStringAsync()).TryGetValue("text", out text) && text is string)
                        return ((string)text).Trim();
                    throw new InvalidOperationException(L.T("the.dictation.response.contains.no.text"));
                }
            }
        }

        public async Task<string[]> Weather(string city)
        {
            if (string.IsNullOrWhiteSpace(city)) throw new ArgumentException(L.T("enter.a.city.in.settings"));
            string geocode = "https://geocoding-api.open-meteo.com/v1/search?count=1&language=" + L.Language + "&name=" + Uri.EscapeDataString(city);
            var search = Json(await http.GetStringAsync(geocode));
            object value;
            IList results = search.TryGetValue("results", out value) ? value as IList : null;
            if (results == null || results.Count == 0)
                throw new InvalidOperationException(L.T("city.not.found.check.the.name"));
            var place = (Dictionary<string, object>)results[0];
            string label = Convert.ToString(place["name"]);
            if (place.TryGetValue("country", out value)) label += ", " + value;
            var invariant = CultureInfo.InvariantCulture;
            string query = string.Format(invariant,
                "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}&current=temperature_2m,apparent_temperature,weather_code,wind_speed_10m",
                place["latitude"], place["longitude"]);
            var forecast = (Dictionary<string, object>)Json(await http.GetStringAsync(query))["current"];
            return new[]
            {
                label,
                L.T("weather.temp", Convert.ToDouble(forecast["temperature_2m"], invariant)),
                L.T("weather.details", WeatherCode(Convert.ToInt32(forecast["weather_code"], invariant)),
                    Convert.ToDouble(forecast["apparent_temperature"], invariant),
                    Convert.ToDouble(forecast["wind_speed_10m"], invariant))
            };
        }

        private static string WeatherCode(int code)
        {
            if (code == 0) return L.T("clear.2");
            if (code <= 2) return L.T("partly.cloudy");
            if (code == 3) return L.T("overcast");
            if (code <= 48) return L.T("fog");
            if (code <= 57) return L.T("drizzle");
            if (code <= 67) return L.T("rain");
            if (code <= 77) return L.T("snow");
            if (code <= 82) return L.T("heavy.rain");
            if (code <= 86) return L.T("snow.showers");
            return L.T("thunderstorm");
        }

        public static async Task<string> PingHost(string host)
        {
            IPAddress address;
            if(!IPAddress.TryParse(host.Trim(),out address)){
                var resolve=Dns.GetHostAddressesAsync(host.Trim());
                if(await Task.WhenAny(resolve,Task.Delay(4000))!=resolve) return L.T("dns.did.not.respond");
                address=(await resolve).OrderBy(a=>a.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork).First();
            }
            var times = new List<long>();
            using(var ping = new Ping()){
                for(int i=0;i<4;i++){
                    try{
                        var reply=await ping.SendPingAsync(address,1150);
                        if(reply.Status==IPStatus.Success) times.Add(reply.RoundtripTime);
                    }catch(PingException){ break; }
                    if(i==1 && times.Count==0) break;
                }
            }
            if(times.Count>0 && (times.Max()>0 || IPAddress.IsLoopback(address))) return L.T("icmp.0.0.ms.1.2", times.Average(),times.Min(),times.Max(),times.Count);
            bool zero=times.Count>0;
            times.Clear();
            for(int i=0;i<3;i++){
                using(var connection=new System.Net.Sockets.TcpClient(address.AddressFamily)){
                    var watch=Stopwatch.StartNew();
                    try{
                        var task=connection.ConnectAsync(address,443);
                        if(await Task.WhenAny(task,Task.Delay(1800))==task){
                            await task;
                            times.Add((long)Math.Ceiling(watch.Elapsed.TotalMilliseconds));
                        }
                    } catch(System.Net.Sockets.SocketException){}
                }
            }
            return times.Count==0 ? (zero ? L.T("icmp.1.ms.tcp.443.unavailable") : L.T("no.reply.over.icmp.or.tcp")) : L.T("tcp.latency", times.Average(), zero ? L.T("icmp.1.ms") : L.T("icmp.unavailable"));
        }

        public async Task<string> Speed(int downloadBytes = 20000000, int uploadBytes = 5000000)
        {
            const string host = "https://speed.cloudflare.com";
            using (var budget = new CancellationTokenSource(TimeSpan.FromSeconds(50)))
            {
                CancellationToken token = budget.Token;
                using (HttpResponseMessage warmup = await http.GetAsync(host + "/__down?bytes=0", token))
                    warmup.EnsureSuccessStatusCode();
                var clock = Stopwatch.StartNew();
                long downloaded = 0;
                using (HttpResponseMessage response = await http.GetAsync(host + "/__down?bytes=" + downloadBytes.ToString(CultureInfo.InvariantCulture),
                    HttpCompletionOption.ResponseHeadersRead, token))
                {
                    response.EnsureSuccessStatusCode();
                    using (Stream stream = await response.Content.ReadAsStreamAsync())
                    {
                        var buffer = new byte[65536];
                        int count;
                        while ((count = await stream.ReadAsync(buffer, 0, buffer.Length, token)) > 0) downloaded += count;
                    }
                }
                if (downloaded != downloadBytes) throw new IOException(L.T("the.server.returned.incomplete.test.data"));
                double down = downloaded * 8 / (Math.Max(.001, clock.Elapsed.TotalSeconds) * 1000000);
                var bytes = new byte[uploadBytes];
                using (var content = new ByteArrayContent(bytes))
                {
                    content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                    clock.Restart();
                    using (HttpResponseMessage response = await http.PostAsync(host + "/__up", content, token))
                        response.EnsureSuccessStatusCode();
                }
                double up = bytes.Length * 8 / (Math.Max(.001, clock.Elapsed.TotalSeconds) * 1000000);
                return L.T("0.0.0.mbps.1.0", down, up);
            }
        }

        public void Dispose() { http.Dispose(); }
    }

    internal sealed class VoiceRecorder : IDisposable
    {
        private const int SampleRate = 16000, BytesPerSecond = SampleRate * 2, BufferSize = BytesPerSecond / 5;
        private const int MaximumBytes = BytesPerSecond * 600;
        private static readonly int RecordedOffset = (int)Marshal.OffsetOf(typeof(WaveHeader), "Recorded");
        private readonly CancellationTokenSource stop = new CancellationTokenSource();
        public readonly Task<string> Completion;
        public readonly Stopwatch Clock = Stopwatch.StartNew();

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct WaveFormat
        {
            public ushort Format, Channels;
            public uint Rate, BytesPerSecond;
            public ushort Align, Bits, Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveHeader
        {
            public IntPtr Data;
            public uint Length, Recorded;
            public IntPtr User;
            public uint Flags, Loops;
            public IntPtr Next, Reserved;
        }

        private sealed class Buffer
        {
            public IntPtr Data, Header;
            public bool Prepared;
        }

        [DllImport("winmm.dll")] private static extern uint waveInOpen(out IntPtr device, uint id, ref WaveFormat format, IntPtr callback, IntPtr user, uint flags);
        [DllImport("winmm.dll")] private static extern uint waveInPrepareHeader(IntPtr device, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern uint waveInUnprepareHeader(IntPtr device, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern uint waveInAddBuffer(IntPtr device, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern uint waveInStart(IntPtr device);
        [DllImport("winmm.dll")] private static extern uint waveInReset(IntPtr device);
        [DllImport("winmm.dll")] private static extern uint waveInClose(IntPtr device);
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern uint waveInGetErrorText(uint code, StringBuilder text, uint capacity);

        public VoiceRecorder(string path)
        {
            Completion = Task.Run(() => Record(path, stop.Token));
        }

        internal static bool SupportsDictation(){
            var format=new WaveFormat{Format=1,Channels=1,Rate=SampleRate,BytesPerSecond=BytesPerSecond,Align=2,Bits=16};
            IntPtr unused;
            // WAVE_FORMAT_QUERY does not open the microphone or record audio.
            return waveInOpen(out unused,uint.MaxValue,ref format,IntPtr.Zero,IntPtr.Zero,1)==0;
        }

        private static void Check(uint code)
        {
            if (code == 0) return;
            var text = new StringBuilder(160);
            waveInGetErrorText(code, text, (uint)text.Capacity);
            throw new InvalidOperationException(L.T("microphone.3") + text + " (" + code + ")");
        }

        private static int Copy(Buffer buffer, byte[] block, BinaryWriter writer, int remaining)
        {
            var header = (WaveHeader)Marshal.PtrToStructure(buffer.Header, typeof(WaveHeader));
            int count = Math.Min(remaining, (int)header.Recorded) & ~1;
            if (count > 0)
            {
                Marshal.Copy(buffer.Data, block, 0, count);
                writer.Write(block, 0, count);
            }
            return count;
        }

        private static string Record(string path, CancellationToken token)
        {
            var format = new WaveFormat { Format = 1, Channels = 1, Rate = SampleRate, BytesPerSecond = BytesPerSecond, Align = 2, Bits = 16 };
            IntPtr device;
            Check(waveInOpen(out device, uint.MaxValue, ref format, IntPtr.Zero, IntPtr.Zero, 0));
            var buffers = new List<Buffer>();
            uint headerSize = (uint)Marshal.SizeOf(typeof(WaveHeader));
            string temp = path + ".partial";
            try
            {
                for (int i = 0; i < 5; i++)
                {
                    var buffer = new Buffer();
                    buffers.Add(buffer);
                    buffer.Data = Marshal.AllocHGlobal(BufferSize);
                    buffer.Header = Marshal.AllocHGlobal((int)headerSize);
                    Marshal.StructureToPtr(new WaveHeader { Data = buffer.Data, Length = BufferSize }, buffer.Header, false);
                    Check(waveInPrepareHeader(device, buffer.Header, headerSize));
                    buffer.Prepared = true;
                    Check(waveInAddBuffer(device, buffer.Header, headerSize));
                }
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite))
                using (var writer = new BinaryWriter(file))
                {
                    WriteWaveHeader(writer, 0);
                    int written = 0, current = 0;
                    var block = new byte[BufferSize];
                    Check(waveInStart(device));
                    while (!token.IsCancellationRequested && written < MaximumBytes)
                    {
                        Buffer buffer = buffers[current];
                        var header = (WaveHeader)Marshal.PtrToStructure(buffer.Header, typeof(WaveHeader));
                        if ((header.Flags & 1) == 0)
                        {
                            token.WaitHandle.WaitOne(20);
                            continue;
                        }
                        written += Copy(buffer, block, writer, MaximumBytes - written);
                        Marshal.WriteInt32(buffer.Header, RecordedOffset, 0);
                        Check(waveInAddBuffer(device, buffer.Header, headerSize));
                        current = (current + 1) % buffers.Count;
                    }
                    Check(waveInReset(device));
                    for (int i = 0; i < buffers.Count; i++)
                        written += Copy(buffers[(current + i) % buffers.Count], block, writer, MaximumBytes - written);
                    if (written == 0) throw new InvalidOperationException(L.T("no.audio.received.check.your.windows"));
                    file.Position = 0;
                    WriteWaveHeader(writer, written);
                }
                File.Move(temp, path);
                return path;
            }
            finally
            {
                waveInReset(device);
                foreach (Buffer buffer in buffers)
                {
                    uint released = buffer.Prepared ? waveInUnprepareHeader(device, buffer.Header, headerSize) : 0;
                    if (released == 0)
                    {
                        Marshal.FreeHGlobal(buffer.Header);
                        Marshal.FreeHGlobal(buffer.Data);
                    }
                }
                waveInClose(device);
                if (File.Exists(temp) && new FileInfo(temp).Length <= 44) File.Delete(temp);
            }
        }

        internal static void WriteWaveHeader(BinaryWriter writer, int length)
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(length + 36);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16); writer.Write((ushort)1);
            writer.Write((ushort)1); writer.Write(SampleRate); writer.Write(BytesPerSecond);
            writer.Write((ushort)2); writer.Write((ushort)16); writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(length);
        }

        public void Stop() { stop.Cancel(); }
        public void Dispose() { stop.Dispose(); }
    }

    internal sealed class ClipboardHistory
    {
        private const string DataFile = "clipboard.json";
        private readonly Store store;
        public readonly List<Clip> Entries;

        public ClipboardHistory(Store store)
        {
            this.store = store;
            Entries = store.Read<List<Clip>>(DataFile);
        }

        public bool Record(Settings settings)
        {
            return Record(Clipboard.GetDataObject(), settings);
        }

        internal bool Record(IDataObject data, Settings settings)
        {
            if (!settings.Clipboard || data == null || data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing", false) ||
                data.GetDataPresent("Password", false)) return false;
            if (IsHistoryDisabled(data)) return false;
            var clip = new Clip { At = DateTime.UtcNow };
            if (data.GetDataPresent(DataFormats.FileDrop))
            {
                if (!settings.TrackFiles) return false;
                clip.Kind = "files";
                clip.Files = (data.GetData(DataFormats.FileDrop) as string[] ?? new string[0]).Take(250).ToArray();
                if (clip.Files.Length == 0) return false;
            }
            else if (data.GetDataPresent(DataFormats.UnicodeText))
            {
                clip.Kind = "text";
                clip.Text = data.GetData(DataFormats.UnicodeText) as string ?? "";
                if (clip.Text.Length == 0 || clip.Text.Length > 250000) return false;
            }
            else if (settings.TrackImages && data.GetDataPresent(DataFormats.Bitmap))
            {
                clip.Kind = "image";
                var image = data.GetData(DataFormats.Bitmap) as BitmapSource;
                if (image == null || (long)image.PixelHeight * image.PixelWidth > 12000000) return false;
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using (var png = new MemoryStream())
                {
                    encoder.Save(png);
                    if (png.Length > 10 * 1024 * 1024) return false;
                    string imageName;
                    png.Position=0;
                    using (var hash = System.Security.Cryptography.SHA256.Create())
                        imageName = BitConverter.ToString(hash.ComputeHash(png)).Replace("-", "") + ".png";
                    clip.ImageFile = imageName;
                    string path = Path.Combine(store.Folder("clipboard"), imageName);
                    if (!File.Exists(path)) File.WriteAllBytes(path, png.ToArray());
                }
            }
            else return false;

            Clip previous = Entries.Find(item => item.Kind == clip.Kind && item.Text == clip.Text && item.ImageFile == clip.ImageFile &&
                ((item.Files == null && clip.Files == null) ||
                 (item.Files != null && clip.Files != null && item.Files.SequenceEqual(clip.Files, StringComparer.OrdinalIgnoreCase))));
            if (previous != null) { clip.Pinned = previous.Pinned; Entries.Remove(previous); }
            Entries.Insert(0, clip);
            Save(settings.HistoryLimit);
            return true;
        }

        private static bool IsHistoryDisabled(IDataObject data)
        {
            if (!data.GetDataPresent("CanIncludeInClipboardHistory", false)) return false;
            object value = data.GetData("CanIncludeInClipboardHistory", false);
            if (value is int) return (int)value == 0;
            var stream = value as MemoryStream;
            if (stream == null) return true;
            byte[] bytes = stream.ToArray();
            return bytes.Length < 4 || BitConverter.ToInt32(bytes, 0) == 0;
        }

        public void Save(int limit)
        {
            foreach (Clip clip in Entries.Where(item => !item.Pinned).Skip(limit).ToArray()) Entries.Remove(clip);
            store.Write(DataFile, Entries);
            string folder = store.Folder("clipboard");
            var live = new HashSet<string>(Entries.Where(item => item.Kind == "image").Select(item => item.ImageFile), StringComparer.OrdinalIgnoreCase);
            foreach (string file in Directory.EnumerateFiles(folder, "*.png"))
                if (!live.Contains(Path.GetFileName(file))) File.Delete(file);
        }

        public void Clear()
        {
            Entries.Clear();
            Save(0);
            string backup = store.FileAt(DataFile + ".bak");
            if (File.Exists(backup)) File.Delete(backup);
        }

        public string ImagePath(Clip clip) { return Path.Combine(store.Folder("clipboard"), Path.GetFileName(clip.ImageFile)); }

        internal Action<string> WriteText = Clipboard.SetText;
        public void Copy(Clip clip)
        {
            if (clip.Kind == "text") WriteText(clip.Text);
            else if (clip.Kind == "files")
            {
                var paths = new StringCollection();
                paths.AddRange(clip.Files.Where(path => File.Exists(path) || Directory.Exists(path)).ToArray());
                if (paths.Count == 0) throw new FileNotFoundException(L.T("these.files.were.moved.or.deleted"));
                Clipboard.SetFileDropList(paths);
            }
            else
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(ImagePath(clip));
                image.EndInit();
                Clipboard.SetImage(image);
            }
        }
    }

    internal sealed class FileShelf
    {
        private readonly string root;
        public FileShelf(Store store) { root = store.Folder("shelf"); }

        public string PathOf(ShelfItem item)
        {
            Guid id;
            if (item==null || item.Name=="." || item.Name==".." || !Guid.TryParseExact(item.Id, "N", out id) || Path.GetFileName(item.Name) != item.Name || string.IsNullOrWhiteSpace(item.Name))
                throw new IOException(L.T("invalid.shelf.entry"));
            return Path.Combine(root, item.Id, item.Name);
        }

        public ShelfItem Add(string source)
        {
            source = Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (source.Length == 2 && source[1] == ':') throw new IOException(L.T("select.a.file.or.folder"));
            if (root.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                source.Equals(root, StringComparison.OrdinalIgnoreCase))
                throw new IOException(L.T("the.shelf.cannot.be.copied.into"));
            var item = new ShelfItem { Id = Guid.NewGuid().ToString("N"), Name = Path.GetFileName(source) };
            string final = PathOf(item);
            string parent = Path.GetDirectoryName(final);
            string staging = parent + ".pending";
            Directory.CreateDirectory(staging);
            try
            {
                Copy(source, Path.Combine(staging, item.Name));
                Directory.Move(staging, parent);
            }
            catch
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
                throw;
            }
            return item;
        }

        public bool RestoreIndex(List<ShelfItem> saved)
        {
            int removed = saved.RemoveAll(item =>
            {
                try{
                    string path=PathOf(item);
                    return !File.Exists(path) && !Directory.Exists(path);
                }catch(IOException){return true;}catch(ArgumentException){return true;}
            });
            var known = new HashSet<string>(saved.Select(item => item.Id), StringComparer.OrdinalIgnoreCase);
            bool changed = removed > 0;
            foreach (string folder in Directory.EnumerateDirectories(root))
            {
                string idText = Path.GetFileName(folder);
                Guid id;
                if (!Guid.TryParseExact(idText, "N", out id) || known.Contains(idText)) continue;
                string entry = Directory.EnumerateFileSystemEntries(folder).FirstOrDefault();
                if (entry == null) continue;
                saved.Insert(0, new ShelfItem { Id = idText, Name = Path.GetFileName(entry) });
                changed = true;
            }
            return changed;
        }

        private static void Copy(string source, string destination)
        {
            var paths = new Stack<KeyValuePair<string, string>>();
            paths.Push(new KeyValuePair<string, string>(source, destination));
            while (paths.Count > 0)
            {
                var path = paths.Pop();
                FileAttributes attributes = File.GetAttributes(path.Key);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException(L.T("symbolic.links.and.online.only.files"));
                if ((attributes & FileAttributes.Directory) == 0)
                {
                    File.Copy(path.Key, path.Value);
                    File.SetAttributes(path.Value, FileAttributes.Normal);
                    continue;
                }
                Directory.CreateDirectory(path.Value);
                foreach (string child in Directory.EnumerateFileSystemEntries(path.Key))
                    paths.Push(new KeyValuePair<string, string>(child, Path.Combine(path.Value, Path.GetFileName(child))));
            }
        }

        public void Remove(ShelfItem item)
        {
            string parent = Path.GetDirectoryName(PathOf(item));
            if (Directory.Exists(parent)) Directory.Delete(parent, true);
        }
    }
}
