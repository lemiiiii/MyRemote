using System;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class MyRemote {
    // Capture handles only; never read window content or change system policies.
    delegate bool EnumerateWindow(IntPtr hwnd,IntPtr param);
    [DllImport("user32.dll")]static extern bool EnumWindows(EnumerateWindow proc,IntPtr param);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr h,int cmd);
    [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr hwnd,int cmd);
    [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int size);
    [StructLayout(LayoutKind.Sequential)]struct LastInput { public int size,time; }
    static bool Batch(int eligible,int minimized,bool idle,long duration){
        return eligible>=2 && eligible==minimized && idle && duration>=0 && duration<=750;
    }
    static bool WindowTests(){
        return Batch(3,3,true,400)&&!Batch(1,1,true,0)&&!Batch(3,2,true,40)&&
               !Batch(2,2,false,300)&&!Batch(4,4,true,900);
    }
    static bool OrdinaryWindow(IntPtr h){
        int cloak;
        return IsWindowVisible(h)&&GetWindow(h,4)==IntPtr.Zero &&
               (GetWindowLong(h,-20)&0x08000088)==0 && (GetWindowLong(h,-16)&0x20000)!=0 &&
               DwmGetWindowAttribute(h,14,out cloak,4)==0 && cloak==0;
    }
    sealed class LaunchWatch : IDisposable{
        readonly Dictionary<IntPtr,int> original=new Dictionary<IntPtr,int>();
        readonly Stopwatch age=Stopwatch.StartNew();
        readonly Timer tick=new Timer{Interval=150};
        readonly Func<bool> connected;
        long first=-1;
        LastInput previous=new LastInput{size=8};
        bool pending;
        public LaunchWatch(IntPtr app,Func<bool> ready){
            connected=ready;
            EnumWindows((h,_)=>{
                int pid;
                if(h!=app && !IsIconic(h)&&OrdinaryWindow(h)&&GetWindowThreadProcessId(h,out pid)!=0)
                    original[h]=pid;
                return true;
            },IntPtr.Zero);
            if(original.Count<2||!GetLastInputInfo(ref previous))return;
            tick.Tick+=delegate{try{Check();}catch(Exception){Dispose();}};
            tick.Start();
        }
        void Check(){
            var time=age.ElapsedMilliseconds;
            if(time>45000){Dispose();return;}
            var input=new LastInput{size=8};
            if(!GetLastInputInfo(ref input)){Dispose();return;}
            bool idle=input.time==previous.time;previous=input;
            int minimized=0;
            foreach(var pair in original){
                int pid;
                if(GetWindowThreadProcessId(pair.Key,out pid)==0||pid!=pair.Value||!IsWindowVisible(pair.Key)){
                    Dispose();return;
                }
                if(IsIconic(pair.Key))minimized++;
            }
            if(minimized==0){if(first>=0)Dispose();return;}
            if(first<0)first=time;
            if(!idle||time-first>6500){Dispose();return;}
            if(!pending)pending=Batch(original.Count,minimized,idle,time-first);
            if((!pending&&time-first>750)||(pending&&minimized!=original.Count)){Dispose();return;}
            if(!pending||!connected())return;
            Dispose();
            foreach(var pair in original.Reverse()){
                int pid;
                if(GetWindowThreadProcessId(pair.Key,out pid)!=0&&pid==pair.Value&&IsIconic(pair.Key)&&OrdinaryWindow(pair.Key))
                    ShowWindowAsync(pair.Key,4); // SW_SHOWNOACTIVATE
            }
        }
        bool stopped;
        public void Dispose(){if(stopped)return;stopped=true;tick.Stop();tick.Dispose();}
    }
    LaunchWatch hostWatch,clientWatch;
    void StopLaunchWatch(bool remote){
        var w=remote?hostWatch:clientWatch;
        if(w!=null)w.Dispose();
        if(remote)hostWatch=null;else clientWatch=null;
    }
    void WatchLaunch(bool remote,RateMailbox bridge=null){
        StopLaunchWatch(remote);
        try{
            if(remote)hostWatch=new LaunchWatch(Handle,()=>bridge!=null&&bridge.Live()[0]>0);
            else clientWatch=new LaunchWatch(Handle,()=>Running&&!closingStream&&IsVideo(StreamWindow()));
        }catch(Exception){StopLaunchWatch(remote);}
    }
}
