using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Accessibility;

namespace Naro
{
    internal static partial class Platform
    {
        private delegate bool MusicWindowVisitor(IntPtr child, IntPtr data);
        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr parent, MusicWindowVisitor callback, IntPtr data);
        [DllImport("oleacc.dll")]
        private static extern int AccessibleObjectFromWindow(IntPtr window, uint id, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IAccessible accessible);
        [DllImport("oleacc.dll")]
        private static extern int AccessibleChildren(IAccessible parent, int start, int count,
            [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2, ArraySubType = UnmanagedType.Struct)] object[] children,
            out int returned);

        // Chromium may initially expose just a busy document. Request web
        // accessibility for this window before walking its player controls.
        [ComImport,Guid("6D5140C1-7436-11CE-8034-00AA006009FA"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAccessibleServices
        {
            [PreserveSig] int QueryService(ref Guid service,ref Guid iid,out IntPtr value);
        }

        private static void RequestPlayerTree(IntPtr window)
        {
            var client=typeof(IAccessible).GUID;
            IAccessible root;
            if(AccessibleObjectFromWindow(window,unchecked((uint)-4),ref client,out root)<0)return;
            var services=root as IAccessibleServices;
            if(services==null)return;
            var ia2=new Guid("E89F726E-C4F4-4C19-BB19-B647D7FA8478");
            IntPtr result;
            if(services.QueryService(ref client,ref ia2,out result)>=0 && result!=IntPtr.Zero)Marshal.Release(result);
            if(services.QueryService(ref ia2,ref ia2,out result)>=0 && result!=IntPtr.Zero)Marshal.Release(result);
        }

        [DllImport("user32.dll")]private static extern IntPtr GetWindow(IntPtr window,int relation);
        private static IntPtr RevealMusicWindow(IntPtr window)
        {
            if(GetForegroundWindow()==window || (GetWindowLong(window,-20)&8)!=0)return IntPtr.Zero;
            // Skip hidden helper windows. Never restore relative to a topmost
            // window, which would change the player's always-on-top flag.
            IntPtr above=GetWindow(window,3);
            for(int i=0;i<256 && above!=IntPtr.Zero && above!=window;i++){
                if((GetWindowLong(above,-20)&8)!=0)break;
                if(IsWindowVisible(above) && !IsIconic(above))
                    return SetWindowPos(window,IntPtr.Zero,0,0,0,0,0x13)?above:IntPtr.Zero;
                above=GetWindow(above,3);
            }
            return IntPtr.Zero;
        }

        private static void RestoreMusicWindow(IntPtr window,IntPtr previous)
        {
            if(previous!=IntPtr.Zero && IsWindowVisible(previous) &&
                GetForegroundWindow()!=window && (GetWindowLong(previous,-20)&8)==0)
                SetWindowPos(window,previous,0,0,0,0,0x13);
        }
        private static readonly SemaphoreSlim PlayerAccess = new SemaphoreSlim(1);
        private const int Unavailable = 1, Pressed = 8, Checked = 16, Mixed = 32, Invisible = 0x8000, Offscreen = 0x10000;

        private sealed class MusicElement
        {
            public readonly IAccessible Owner;
            public readonly int Id;
            public MusicElement(IAccessible owner, int id) { Owner = owner; Id = id; }
        }

        private static IEnumerable<MusicElement> MusicTree(MusicElement element, Func<bool> pending)
        {
            var queue = new Queue<MusicElement>();
            queue.Enqueue(element);
            for (int visited = 0; queue.Count > 0 && visited < 1800 && pending(); visited++)
            {
                var node = queue.Dequeue();
                yield return node;
                if (node.Id != 0) continue;
                int count;
                try { count = node.Owner.accChildCount; }
                catch (COMException) { continue; }
                if (count < 1) continue;
                var children = new object[Math.Min(count, 1000)];
                int returned;
                if (AccessibleChildren(node.Owner, 0, children.Length, children, out returned) < 0) continue;
                for (int i = 0; i < returned; i++)
                {
                    var child = children[i] as IAccessible;
                    if (child != null) queue.Enqueue(new MusicElement(child, 0));
                    else if (children[i] is int) queue.Enqueue(new MusicElement(node.Owner, (int)children[i]));
                }
            }
        }

        internal static bool? LikedLabel(string name,int state){
            if(name==null || (state&Mixed)!=0)return null;
            switch(name.Trim().ToLowerInvariant()){
                case "убрать лайк":case "unlike":case "remove from liked songs":case "remove from your library":
                case "удалить из любимых треков":case "удалить из медиатеки":case "remove from favorites":
                case "убрать из избранного":case "remove like":case "снять отметку «нравится»":return true;
                case "нравится":case "like":case "like this song":case "like this track":case "favorite":
                case "добавить в избранное":case "add to favorites":case "save to liked songs":
                case "save to your library":case "add to liked songs":case "добавить в любимые треки":
                case "сохранить в медиатеку":case "отметить как понравившееся":
                    return (state&(Pressed|Checked))!=0;
                default:return null;
            }
        }

        private static MusicElement FindMusicHeart(IntPtr renderer, string title, bool allowOffscreen, Func<bool> pending)
        {
            var iid = typeof(IAccessible).GUID;
            IAccessible root;
            if (AccessibleObjectFromWindow(renderer, unchecked((uint)-4), ref iid, out root) < 0 || root == null) return null;

            foreach (var node in MusicTree(new MusicElement(root, 0), pending))
            {
                string name;
                try { name = node.Owner.get_accName(node.Id); }
                catch (COMException) { continue; }
                if (node.Id != 0 || (name != "Плеер" && name != "Player" && name!="Now playing bar" && name!="Now Playing" &&
                    name!="Сейчас играет" && name!="Панель воспроизведения" && name!="Playback controls" && name!="Now playing")) continue;
                bool trackFound = false;
                MusicElement heart = null;
                foreach (var child in MusicTree(node, pending))
                {
                    try
                    {
                        var label = child.Owner.get_accName(child.Id);
                        if (string.Equals(label == null ? null : label.Trim(), title, StringComparison.OrdinalIgnoreCase))
                            trackFound = true;
                        if (!LikedLabel(label,0).HasValue) continue;
                        var role = child.Owner.get_accRole(child.Id);
                        var flags = child.Owner.get_accState(child.Id);
                        int ignored = allowOffscreen ? Unavailable : Unavailable | Invisible | Offscreen;
                        if (!(role is int) || !(flags is int) || ((int)flags & ignored) != 0) continue;
                        if ((int)role != 0x2b && (int)role != 0x2c && (int)role != 0x3e && (int)role != 0x14) continue;

                        if (heart != null) { heart = null; break; }
                        heart = child;
                    }
                    catch (COMException) { }
                }
                if (!trackFound || heart == null) continue;
                return heart;
            }
            return null;
        }

        private static bool? HeartState(MusicElement button)
        {
            if (button == null) return null;
            var state = button.Owner.get_accState(button.Id);
            if (!(state is int) || ((int)state & Mixed) != 0) return null;
            string label = button.Owner.get_accName(button.Id);
            return LikedLabel(label,(int)state);
        }

        internal static async Task<bool?> TrackLike(string source,string title, bool toggle, Func<bool> isCurrent)
        {
            if (string.IsNullOrWhiteSpace(title) || !await PlayerAccess.WaitAsync(toggle ? 2000 : 0)) return null;
            var elapsed = Stopwatch.StartNew();
            Func<bool> pending = () => elapsed.ElapsedMilliseconds < 2600 && isCurrent();
            var work = Task.Run<bool?>(() =>
            {
                try
                {
                    using (var app = source!="Яндекс Музыка" ? FindMusicWindow(source) : FindMusicWindow("Яндекс Музыка") ?? FindMusicWindow("YandexMusic") ?? FindMusicWindow("Yandex Music"))
                    {
                        if (app == null || !pending()) return null;
                        var window = app.MainWindowHandle;
                        bool minimized=IsIconic(window),yandex=source=="Яндекс Музыка";
                        IntPtr previous=IntPtr.Zero;
                        try
                        {
                            if(yandex)RequestPlayerTree(window);
                            if(toggle && minimized){
                                ShowWindowAsync(window,yandex?4:9);
                                for(int i=0;i<10 && IsIconic(window) && pending();i++)Thread.Sleep(45);
                                if(IsIconic(window))return null;
                            }
                            // When occluded, Electron may expose the previous song and
                            // accept a click without updating the pressed state. Reveal
                            // only on explicit clicks and keep keyboard focus in Naro.
                            if(toggle && yandex)previous=RevealMusicWindow(window);
                            if(toggle && (previous!=IntPtr.Zero || minimized))Thread.Sleep(yandex?550:400);
                            if(!pending())return null;
                            var renderers = new List<IntPtr>();
                            EnumChildWindows(window, (child, data) =>
                            {
                                var name = new StringBuilder(80);
                                GetClassName(child, name, name.Capacity);
                                if (name.ToString() == "Chrome_RenderWidgetHostHWND") renderers.Add(child);
                                return pending();
                            }, IntPtr.Zero);
                            renderers.Add(window);
                            // The document arrives asynchronously on a cold Electron session.
                            for(int pass=0;pass<(yandex?4:1) && pending();pass++){
                            if(pass!=0)Thread.Sleep(pass*90);
                            foreach (var renderer in renderers)
                            {
                                if (!pending()) break;
                                var button = FindMusicHeart(renderer, title.Trim(), minimized && !toggle, pending);
                                var state = HeartState(button);
                                if (!state.HasValue) continue;
                                if (!toggle) return state;
                                if (!pending()) return null;
                                // Never retry the action itself on a transient accessibility failure.
                                button.Owner.accDoDefaultAction(button.Id);
                                while (pending())
                                {
                                    Thread.Sleep(100);
                                    bool? after=null;
                                    try{after=HeartState(button);}catch(COMException){}
                                    if(!after.HasValue || after==state)
                                        after=HeartState(FindMusicHeart(renderer, title.Trim(), false, pending));
                                    if (after.HasValue && after != state) {
                                        Thread.Sleep(110);
                                        if(!pending())return null;
                                        var confirmed=HeartState(FindMusicHeart(renderer,title.Trim(),false,pending));
                                        if(confirmed==after)return confirmed;
                                    }
                                }
                                return null;
                            }
                            }
                            return null;
                        }
                        finally {
                            RestoreMusicWindow(window,previous);
                            if(minimized && toggle)ShowWindowAsync(window,7);
                        }
                    }
                }
                catch (COMException) { return null; }
                catch (InvalidCastException) { return null; }
                catch (InvalidOperationException) { return null; }
                catch (ArgumentException) { return null; }
                catch (UnauthorizedAccessException) { return null; }
                finally { PlayerAccess.Release(); }
            });
            return await Task.WhenAny(work, Task.Delay(2800)) == work ? await work : null;
        }
    }
}
