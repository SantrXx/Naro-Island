using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private sealed class BeatCapture : WasapiCapture
        {
            internal BeatCapture(MMDevice output):base(output,false,24){}
            protected override AudioClientStreamFlags GetAudioClientStreamFlags()
            {
                return base.GetAudioClientStreamFlags() | AudioClientStreamFlags.Loopback;
            }
        }
        private BeatCapture spectrum;
        private MMDevice spectrumDevice;
        private Border soundTint;
        private readonly float[] pendingPeaks=new float[10],framePeaks=new float[10];
        // Keep the audio clock separate from WPF. Empty render frames between
        // packets are not silence, and a single onset should not flash for one frame.
        internal sealed class PulseEnvelope
        {
            readonly double[] average=new double[3],peak=new double[3],value=new double[3];
            double sincePacket;
            public void Reset(){Array.Clear(average,0,3);Array.Clear(peak,0,3);Array.Clear(value,0,3);sincePacket=0;}
            public double Level(int band){return value[band];}
            public void Step(float[] data,double delta){
                double dt=Math.Max(0,Math.Min(.08,delta));
                sincePacket+=dt;
                double change=1-Math.Exp(-Math.Min(.1,sincePacket)/.42);
                double rise=1-Math.Exp(-dt/.036),fall=1-Math.Exp(-dt/.185);
                double beat=0;
                for(int i=0;i<3;i++){
                    if(data!=null){
                        double level=0;
                        for(int j=i*3;j<i*3+4;j++)level=Math.Max(level,data[j]);
                        double onset=Math.Max(0,level-average[i]*1.3-.0015)/(level+.014);
                        average[i]+=(level-average[i])*change;
                        if(i==0)beat=onset;
                        double target=38*Math.Min(1,Math.Sqrt(level)*4)+58*onset+(32-6*i)*beat;
                        peak[i]=Math.Max(target,peak[i]*Math.Exp(-sincePacket/.085));
                    }else if(sincePacket>.065){
                        peak[i]=0;average[i]*=Math.Exp(-dt/.42);
                    }
                    value[i]+=(peak[i]-value[i])*(peak[i]>value[i]?rise:fall);
                    if(value[i]<.3 && peak[i]==0)value[i]=0;
                }
                if(data!=null)sincePacket=0;
            }
        }
        private readonly PulseEnvelope soundPulse=new PulseEnvelope();
        private bool haveAudio;
        private long previousFrame;
        private void PaintAudioFrame(object sender,EventArgs args)
        {
            if(spectrum==null || soundTint==null || !soundTint.IsVisible || !expanded)return;
            bool fresh;
            lock(pendingPeaks){
                fresh=haveAudio;haveAudio=false;
                if(fresh){
                    Array.Copy(pendingPeaks,framePeaks,10);
                    Array.Clear(pendingPeaks,0,10);
                }
            }
            long now=System.Diagnostics.Stopwatch.GetTimestamp();
            double dt=previousFrame==0?1.0/60:(now-previousFrame)/(double)System.Diagnostics.Stopwatch.Frequency;
            previousFrame=now;
            soundPulse.Step(fresh?framePeaks:null,dt);
            PaintSound();
        }

        private Border CreateSpectrum()
        {
            var accent=((SolidColorBrush)Ui.Brush("Accent")).Color;
            var fill=new LinearGradientBrush{StartPoint=new Point(0,.15),EndPoint=new Point(1,.85)};
            for(int i=0;i<3;i++){
                var color=accent;
                color.A=0;
                fill.GradientStops.Add(new GradientStop(color,i*.5));
            }
            soundTint=new Border{Background=fill,CornerRadius=new CornerRadius(18),
                IsHitTestVisible=false,Visibility=Visibility.Collapsed};
            var menu=new ContextMenu();
            var toggle=new MenuItem{Header=Ui.Text(L.T("rec.spectrum")),IsCheckable=true,IsChecked=settings.ShowSpectrum};
            toggle.Click+=(s,e)=>Safe(L.T("rec.spectrum"),()=>{
                settings.ShowSpectrum=toggle.IsChecked;store.Write("settings.json",settings);UpdateSpectrum();
            });
            menu.Items.Add(toggle);
            menu.Opened+=(s,e)=>dialogDepth++;menu.Closed+=(s,e)=>dialogDepth--;
            cover.ContextMenu=menu;
            return soundTint;
        }

        private void PaintSound()
        {
            var stops=((LinearGradientBrush)soundTint.Background).GradientStops;
            var tone=VisibleAccent(albumColor??manualAccent);
            for(int i=0;i<3;i++){
                double level=soundPulse.Level(i);
                var color=Shade(tone,245,.94-level*.0007);
                color.A=(byte)Math.Round(Math.Min(120,level));
                if(color!=stops[i].Color)stops[i].Color=color;
            }
        }
        private void StopSpectrum()
        {
            var old=spectrum;spectrum=null;
            if(old!=null && soundTint!=null && soundTint.Visibility==Visibility.Visible)restartSpectrum=DateTime.MinValue;
            CompositionTarget.Rendering-=PaintAudioFrame;
            lock(pendingPeaks){Array.Clear(pendingPeaks,0,10);haveAudio=false;}
            previousFrame=0;soundPulse.Reset();
            if(old!=null)try{old.Dispose();}catch(Exception){}
            if(spectrumDevice!=null){try{spectrumDevice.Dispose();}catch(Exception){}spectrumDevice=null;}
            if(soundTint!=null)soundTint.Visibility=Visibility.Collapsed;
        }
        private DateTime restartSpectrum;
        private void UpdateSpectrum()
        {
            if(!expanded || !settings.ShowSpectrum || !IsVisible || currentPage!="home" || soundTint==null ||
                outputName==null || !outputName.IsVisible){
                if(spectrum!=null)StopSpectrum();return;
            }
            if(spectrum==null){
                if((double)GetValue(RevealProperty)<.98 || DateTime.UtcNow<restartSpectrum)return;
                restartSpectrum=DateTime.UtcNow.AddSeconds(5);
                try{
                    using(var devices=new MMDeviceEnumerator())
                        spectrumDevice=devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
                    var capture=spectrum=new BeatCapture(spectrumDevice);
                    var format=capture.WaveFormat;
                    var extended=format as WaveFormatExtensible;
                    bool floating=format.Encoding==WaveFormatEncoding.IeeeFloat ||
                        (extended!=null && extended.SubFormat==new Guid("00000003-0000-0010-8000-00aa00389b71"));
                    if(!floating || format.BitsPerSample!=32){StopSpectrum();return;}
                    var data=new Complex[512];int offset=0;
                    var window=new float[512];var bins=new int[256];var result=new float[10];
                    for(int i=0;i<512;i++)window[i]=(float)FastFourierTransform.HannWindow(i,512);
                    for(int k=1;k<256;k++)bins[k]=Math.Min(9,(int)(Math.Log(k,2)*1.25));
                    capture.DataAvailable+=(s,e)=>{
                        for(int i=0;i+4<=e.BytesRecorded;i+=format.BlockAlign){
                            float sample=BitConverter.ToSingle(e.Buffer,i);
                            if(format.Channels>1 && i+8<=e.BytesRecorded){
                                float right=BitConverter.ToSingle(e.Buffer,i+4);
                                sample=(sample+right)*.5f;
                            }
                            data[offset].X=sample*window[offset];
                            data[offset].Y=0;
                            if(++offset!=512)continue;
                            offset=0;
                            FastFourierTransform.FFT(true,9,data);
                            Array.Clear(result,0,10);
                            for(int k=1;k<256;k++){
                                int bin=bins[k];
                                result[bin]=Math.Max(result[bin],(float)Math.Sqrt(data[k].X*data[k].X+data[k].Y*data[k].Y));
                            }
                            lock(pendingPeaks){
                                if(capture!=spectrum)return;
                                haveAudio=true;
                                for(int j=0;j<10;j++)pendingPeaks[j]=Math.Max(pendingPeaks[j],result[j]);
                            }
                        }
                    };
                    capture.RecordingStopped+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{if(capture==spectrum)StopSpectrum();}));
                    capture.StartRecording();
                    CompositionTarget.Rendering+=PaintAudioFrame;
                }catch(Exception){StopSpectrum();return;}
            }
            soundTint.Visibility=Visibility.Visible;

        }
    }
}
