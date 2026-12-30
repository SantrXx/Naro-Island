using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using NAudio.CoreAudioApi;

namespace Naro
{
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    internal class PolicyClient {}
    [ComImport,Guid("F8679F50-850A-41CF-9C72-430F290290C8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioPolicy
    {
        void GetMixFormat(); void GetDeviceFormat(); void ResetDeviceFormat(); void SetDeviceFormat();
        void GetProcessingPeriod(); void SetProcessingPeriod(); void GetShareMode(); void SetShareMode();
        void GetPropertyValue(); void SetPropertyValue();
        void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)]string id,Role role);
    }
    internal sealed partial class NaroWindow
    {
        private static List<KeyValuePair<string,string>> Endpoints(DataFlow flow,out string current)
        {
            current=null;
            var result=new List<KeyValuePair<string,string>>();
            using(var devices=new MMDeviceEnumerator()){
                try { using(var selected=devices.GetDefaultAudioEndpoint(flow,Role.Multimedia)) if (selected != null) current=selected.ID; }
                catch(COMException){}
                foreach(var endpoint in devices.EnumerateAudioEndPoints(flow,DeviceState.Active))
                    using(endpoint)result.Add(new KeyValuePair<string,string>(endpoint.ID,endpoint.FriendlyName));
            }
            return result;
        }
        private void AttachAudioMenu(Button target, DataFlow flow)
        {
            var menu = new ContextMenu { MinWidth = 248, MaxWidth = 340, PlacementTarget = target };
            target.ContextMenu = menu;
            target.ContextMenuOpening += (s, e) => PopulateAudioMenu(menu, flow);
            menu.Opened += (s, e) => dialogDepth++;
            menu.Closed += (s, e) => dialogDepth--;
        }

        private void ChooseAudio(DataFlow flow)
        {
            var target = flow == DataFlow.Render ? speakerKey : micKey;
            if (target == null || !target.IsVisible || target.ContextMenu.IsOpen) return;
            var menu = target.ContextMenu;
            PopulateAudioMenu(menu, flow);
            Safe(L.T("devices"), () => menu.IsOpen = true);
        }

        private void PopulateAudioMenu(ContextMenu menu, DataFlow flow)
        {
            menu.Items.Clear();
            menu.Items.Add(new MenuItem { Header = Ui.Text(flow == DataFlow.Render ? L.T("audio.output") : L.T("microphone"), 13, "Ink", true), IsEnabled = false });
            Safe(L.T("devices"), () =>
            {
                string current;
                var list = Endpoints(flow, out current);
                foreach (var item in list)
                {
                    var id=item.Key;
                    var entry=new MenuItem{Header=Ui.Text(item.Value,13,current==id?"AccentInk":"Ink"),IsChecked=current==id,
                        Padding=new Thickness(10,8,10,8)};
                    entry.Click+=(s,e)=>Safe(L.T("select.device"),()=>{
                        
                        var policy=(IAudioPolicy)new PolicyClient();
                        try{
                            policy.SetDefaultEndpoint(id,Role.Multimedia);
                            policy.SetDefaultEndpoint(id,Role.Console);
                            policy.SetDefaultEndpoint(id,Role.Communications);
                        }finally{Marshal.ReleaseComObject(policy);}
                        audioRevision++;ReleaseEndpoint();
                        RefreshOverview();
                        string selected;
                        Endpoints(flow,out selected);
                        SetStatus(selected==id ? item.Value : L.T("check.the.device.in.windows.sound"));
                    });
                    menu.Items.Add(entry);
                }
            });
            var fallback = new MenuItem { Header = Ui.Text(L.T("windows.sound.settings"), 12, "Muted") };
            fallback.Click += (s, e) => OpenPath("ms-settings:sound");
            menu.Items.Add(fallback);
        }
    }
}
