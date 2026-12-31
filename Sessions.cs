using System;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Net.NetworkInformation;

partial class MyRemote {
    Button connectButton;
    Timer sessionTick;
    SessionBar bar;
    string lastArgs,lastIP,lastID;
    bool closingStream,exitAfter,repeat,autoRetry;
    int retries;
    readonly Stopwatch elapsed=new Stopwatch();
    [StructLayout(LayoutKind.Sequential)]struct Box{public int left,top,right,bottom;}
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Box b);
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr h,int mode);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int id);
    [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,int msg,IntPtr wp,IntPtr lp);
    bool Running{get{return streamProcess!=null;}}
    IntPtr StreamWindow(){
        if(!Running || streamProcess.HasExited)return IntPtr.Zero;
        int id;
        var front=GetForegroundWindow();
        if(front!=IntPtr.Zero && GetWindowThreadProcessId(front,out id)!=0 && id==streamProcess.Id && IsVideo(front))return front;
        streamProcess.Refresh();
        var h=streamProcess.MainWindowHandle;
        return h!=IntPtr.Zero && GetWindowThreadProcessId(h,out id)!=0 && id==streamProcess.Id?h:IntPtr.Zero;
    }
    void SetupSessions(bool test){
        if(test)return;
        sessionTick=new Timer{Interval=180};
        sessionTick.Tick+=delegate{TickSession();};
        FormClosing+=delegate(object o,FormClosingEventArgs e){
            if(e.CloseReason==CloseReason.UserClosing && transferBusy){MessageBox.Show(this,"文件传输尚未结束。");e.Cancel=true;return;}
            if(e.CloseReason==CloseReason.UserClosing && Running){
                e.Cancel=true;
                if(closingStream)return;
                if(MessageBox.Show(this,"断开本次 Moonlight 串流并退出遥映？\n选择否会保留两个窗口。","结束会话",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                exitAfter=true;EndSession(false);return;
            }
            StopLaunchWatch(true);StopLaunchWatch(false);StopReceiver();StopSharing();CancelProbe();sessionTick.Dispose();
            if(bar!=null)bar.Dispose();
        };
    }
    void SessionLog(string message){
        try{
            Directory.CreateDirectory(folder);
            string path=Path.Combine(folder,"sessions.log");
            if(File.Exists(path)&&new FileInfo(path).Length>512*1024){
                File.Copy(path,path+".1",true);File.WriteAllText(path,"");
            }
            File.AppendAllText(path,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+" "+message+Environment.NewLine);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void StartSession(Process p,string args){
        int pos=args.IndexOf(" --resolution ",StringComparison.Ordinal);
        if(pos>=0)SessionLog("launch"+args.Substring(pos));
        StopSharing();
        currentRate=RequestedMbps(args);
        try{Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"rate-limit.txt"),currentRate.ToString());}
        catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
        if(lastIP!=Address()||currentRate!=suggested||initialRate==0)initialRate=currentRate;
        nextPing=bad=good=suggested=0;latency="";
        nextRatePoll=lastRate=0;targetK=ceilingK=0;
        rateSummary.Text=RateLabel(0,currentRate);
        lastArgs=args;lastIP=streamAddress=Address();
        lastID=(devices.SelectedItem as Peer)==null?null:((Peer)devices.SelectedItem).ID;
        streamProcess=p;streamAttempt++;
        closingStream=repeat=exitAfter=false;
        connectButton.Text="管理会话   ▾";
        elapsed.Restart();lastWindow=IntPtr.Zero;
        status.Text="正在启动 Moonlight…";status.ForeColor=sky;
        p.SynchronizingObject=this;
        p.Exited+=delegate{if(!IsDisposed && streamProcess==p)FinishSession(p);};
        p.EnableRaisingEvents=true;
        sessionTick.Start();
    }
    async void FinishSession(Process p){
        if(streamProcess!=p)return;
        int code=p.ExitCode;
        SessionLog("exit="+code+" seconds="+(int)elapsed.Elapsed.TotalSeconds+" requestedClose="+closingStream+" targetKbps="+targetK+" badSamples="+bad);
        requestShare=false;streamProcess=null;sessionTick.Stop();elapsed.Stop();
        StopLaunchWatch(false);RateUI();
        if(bar!=null)bar.Hide();
        StopSharing();p.Dispose();connectButton.Text="连接桌面     →";
        if(exitAfter){Close();return;}
        bool retry=autoRetry&&!closingStream&&code!=0&&retries<2;
        status.Text=code==0||closingStream?"会话已结束 · 可从「更多」重新连接":"串流退出，返回码 "+code+"。请检查 Moonlight 提示。";
        if(!repeat&&!retry){retries=0;return;}
        int ticket=streamAttempt;
        if(retry){retries++;status.Text="串流异常，准备重连（"+retries+"/2）";}
        await Task.Delay(retry?3000:400);
        if(IsDisposed || ticket!=streamAttempt || Running)return;
        if(lastIP!=host.Text.Trim() || lastID!=null && (devices.SelectedItem==null || ((Peer)devices.SelectedItem).ID!=lastID)){
            status.Text="设备已改变，取消重连。";return;
        }
        try{PrepareStream(lastArgs,retry?retries:0);}catch(Exception ex){status.Text=ex.Message;}
    }
    void FocusSession(){
        var h=StreamWindow();
        if(h==IntPtr.Zero)return;
        if(IsIconic(h))ShowWindow(h,9);
        SetForegroundWindow(h);
    }
    void EndSession(bool reconnect){
        if(!Running||closingStream)return;
        if(streamProcess.HasExited){FinishSession(streamProcess);return;}
        if(!streamProcess.CloseMainWindow()){
            exitAfter=false;MessageBox.Show(this,"窗口尚未就绪，请在 Moonlight 中结束串流。");return;
        }
        StopSharing();closingStream=true;repeat=reconnect;closeAt=elapsed.ElapsedMilliseconds;
        status.Text="正在等待串流窗口关闭…";
    }
    long closeAt;
    IntPtr lastWindow;
    void TickSession(){
        if(!Running)return;
        if(streamProcess.HasExited){FinishSession(streamProcess);return;}
        if(elapsed.ElapsedMilliseconds>=nextRatePoll){
            nextRatePoll=elapsed.ElapsedMilliseconds+2000;
            if(targetK>0 && elapsed.ElapsedMilliseconds-lastRate>5500){
                targetK=ceilingK=0;rateSummary.Text=RateLabel(0,currentRate);
            }
            PollTarget(streamAttempt);
        }
        if(elapsed.ElapsedMilliseconds>=nextPing){
            nextPing=elapsed.ElapsedMilliseconds+2000;MonitorPing(streamAttempt,streamAddress);
        }
        if(closingStream && elapsed.ElapsedMilliseconds-closeAt>7000){
            closingStream=exitAfter=repeat=false;status.Text="窗口未关闭，请先处理 Moonlight 提示。";
        }
        var h=StreamWindow();
        RefreshPaste();
        if(bar==null)bar=new SessionBar(this);
        Box b;
        if(h==IntPtr.Zero || IsIconic(h) || !GetWindowRect(h,out b) || GetForegroundWindow()!=h || closingStream){bar.Hide();return;}
        if(h!=lastWindow){
            lastWindow=h;
            status.Text="Moonlight 窗口已打开 · 鼠标移至窗口顶部中间可显示工具栏。";
            var en=InputLanguage.InstalledInputLanguages.Cast<InputLanguage>().FirstOrDefault(x=>x.Culture.Name=="en-US");
            if(en!=null)PostMessage(h,0x0050,IntPtr.Zero,en.Handle);
        }
        if(requestShare && IsVideo(h)){
            requestShare=false;
            if(share==null && host.Text.Trim()==streamAddress && lastID!=null && devices.SelectedItem!=null && ((Peer)devices.SelectedItem).ID==lastID){
                try{BringPanel(ToggleSharing);}catch(Exception ex){status.Text=ex.Message;}
            }
            return;
        }
        int left=(b.left+b.right-bar.Width)/2,top=Math.Max(Screen.FromHandle(h).Bounds.Top,b.top);
        var hot=new Rectangle(left,top,bar.Width,bar.Visible?72:36);
        if(!hot.Contains(Cursor.Position)){bar.Hide();return;}
        var peer=inventory==null||inventory.Peer==null?null:inventory.Peer.Values.FirstOrDefault(x=>x.IP==streamAddress);
        bar.Caption.Text=elapsed.Elapsed.ToString(@"hh\:mm\:ss")+latency+"\n"+(peer==null?"手动":peer.PathLabel.Replace("在线 · ",""))+" · "+RateLabel(targetK,currentRate);
        bar.PasteState(pasteEnabled&&!hotkeyError);
        bar.Location=new Point(left,top+3);
        if(!bar.Visible)bar.Show();
    }
    void Shortcut(string key){
        var h=StreamWindow();
        if(h==IntPtr.Zero)return;
        if(GetForegroundWindow()!=h)SetForegroundWindow(h);
        if(GetForegroundWindow()==h)SendKeys.SendWait("^%+"+key);
    }
    void BringPanel(Action action){
        if(bar!=null)bar.Hide();
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        Activate();action();
    }
    void SessionMenu(){
        var m=new ContextMenuStrip{Font=Font};
        if(Running){
            m.Items.Add("返回串流 · "+streamAddress,null,delegate{FocusSession();});
            var pasteItem=new ToolStripMenuItem("串流前台 Ctrl+V 等待对端确认（本次共享）"){Checked=pasteEnabled};
            pasteItem.Click+=delegate{TogglePaste();};m.Items.Add(pasteItem);
            m.Items.Add("性能统计",null,delegate{Shortcut("s");});
            m.Items.Add("选择码率并重连",null,delegate{QualityMenu();});
            m.Items.Add("应用当前画质并重连",null,delegate{Reconfigure();});
            m.Items.Add("断开串流",null,delegate{EndSession(false);});
        }else if(lastArgs!=null){
            m.Items.Add("重连 "+lastIP,null,delegate{
                if(lastIP!=host.Text.Trim()||lastID!=null&&(devices.SelectedItem==null||((Peer)devices.SelectedItem).ID!=lastID)){status.Text="请先选中上次设备。";return;}
                try{PrepareStream(lastArgs);}catch(Exception ex){status.Text=ex.Message;}
            });
        }
        if(!Running){
            var ask=new ToolStripMenuItem("下次串流出现画面时申请剪贴板"){Checked=requestShare,CheckOnClick=true};
            ask.CheckedChanged+=delegate{requestShare=ask.Checked;};m.Items.Add(ask);
        }
        var opt=new ToolStripMenuItem("异常退出后重试两次（智能模式第二次用 H.264，最高 30 帧）"){Checked=autoRetry,CheckOnClick=true};
        opt.CheckedChanged+=delegate{autoRetry=opt.Checked;};m.Items.Add(opt);
        m.Items.Add("连接时显示性能统计",null,delegate{overlay=!overlay;status.Text=overlay?"下次连接显示性能统计":"下次连接隐藏性能统计";}).Tag="overlay";
        ((ToolStripMenuItem)m.Items[m.Items.Count-1]).Checked=overlay;
        m.Closed+=delegate{BeginInvoke(new Action(m.Dispose));};
        m.Show(connectButton,new Point(0,connectButton.Height));
    }
    bool overlay,fit,assist,requestShare;
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,System.Text.StringBuilder name,int capacity);
    static bool IsVideo(IntPtr h){
        var name=new System.Text.StringBuilder(128);
        return GetClassName(h,name,name.Capacity)>0 && name.ToString().StartsWith("SDL",StringComparison.OrdinalIgnoreCase);
    }
    long nextPing;
    int bad,good,currentRate,suggested,initialRate;
    string latency="";
    static int Estimate(int current,int cap,int badCount,int goodCount){
        if(badCount>=4)return Math.Min(current,Math.Max(2,current*3/4));
        if(goodCount>=15)return Math.Min(cap,current+Math.Max(1,current/5));
        return current;
    }
    async void MonitorPing(int ticket,string address){
        long ms=-1;
        try{using(var ping=new Ping()){
            var reply=await ping.SendPingAsync(address,950);
            if(reply.Status==IPStatus.Success)ms=reply.RoundtripTime;
        }}catch(Exception){}
        if(IsDisposed||ticket!=streamAttempt||!Running)return;
        latency=ms<0?" · —":(" · "+ms+"ms");
        bad=ms>=90?bad+1:0;good=ms>=0&&ms<45?good+1:0;
        if(assist){
            int rate=Estimate(currentRate,initialRate,bad,good);
            if(rate!=currentRate){
                suggested=rate;
                status.Text="网络参考建议 "+rate+" Mbps · 在管理会话中确认重连生效。";
            }else if(ms<0 || good>=15)suggested=0;
        }
    }
    void QualityMenu(){
        var m=new ContextMenuStrip{Font=Font};
        int[] list=new[]{4,8,15,25,35,50};
        if(suggested>0)list=new[]{suggested}.Concat(list).Distinct().ToArray();
        foreach(int rate in list){
            var item=new ToolStripMenuItem((suggested==rate?"建议 · ":"")+rate+" Mbps"){Checked=currentRate==rate};
            item.Click+=delegate{
                if(!Running||streamAddress!=host.Text.Trim()){MessageBox.Show(this,"请先选中当前串流设备。");return;}
                if(MessageBox.Show(this,"切换到 "+rate+" Mbps 将重连当前应用并停止剪贴板共享，继续吗？","调整码率",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                mbps.Value=rate;
                lastArgs=System.Text.RegularExpressions.Regex.Replace(lastArgs,@" --bitrate \d+"," --bitrate "+rate*1000);
                if(rate!=suggested)initialRate=rate;
                EndSession(true);
            };
            m.Items.Add(item);
        }
        var toggle=new ToolStripMenuItem("根据持续延迟提示调整"){Checked=assist,CheckOnClick=true};
        toggle.CheckedChanged+=delegate{assist=toggle.Checked;suggested=0;};m.Items.Add(toggle);
        m.Closed+=delegate{BeginInvoke(new Action(m.Dispose));};
        m.Show(Cursor.Position);
    }
    void Reconfigure(){
        if(!Running || streamAddress!=host.Text.Trim()){status.Text="请选中当前串流设备。";return;}
        if(MessageBox.Show(this,"确认断开并重新连接当前应用？剪贴板共享将结束。","应用画质",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
        var args=StreamArgs();
        lastArgs=lastArgs.Substring(0,lastArgs.LastIndexOf(" --resolution ",StringComparison.Ordinal))+args.Substring(args.IndexOf(" --resolution ",StringComparison.Ordinal));
        EndSession(true);
    }
    sealed class SessionBar:Form {
        public readonly Label Caption=new Label();
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{get{var cp=base.CreateParams;cp.ExStyle|=0x08000080;return cp;}}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x21){m.Result=(IntPtr)3;return;}base.WndProc(ref m);
        }
        int pos=226;
        Button pasteToggle;
        public void PasteState(bool enabled){
            pasteToggle.Text=enabled?"已开启":"Ctrl+V";
            pasteToggle.BackColor=enabled?Color.FromArgb(39,112,86):BackColor;
        }
        public SessionBar(MyRemote a){
            FormBorderStyle=FormBorderStyle.None;TopMost=true;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
            BackColor=Color.FromArgb(39,41,46);ForeColor=Color.White;Font=new Font("Microsoft YaHei UI",9);
            Caption.SetBounds(5,0,220,44);Caption.TextAlign=ContentAlignment.MiddleCenter;Controls.Add(Caption);
            Add("统计",()=>a.Shortcut("s"));Add("全屏",()=>a.Shortcut("f"));
            Add("切屏",delegate{
                var menu=new ContextMenuStrip();
                menu.Closed+=delegate{if(!IsDisposed)BeginInvoke(new Action(menu.Dispose));};
                for(int i=1;i<=12;i++){int n=i;menu.Items.Add("显示器 "+i,null,delegate{a.Shortcut("{F"+n+"}");});}
                menu.Show(Cursor.Position);
            });
            Add("粘贴",a.ConfirmPaste);
            pasteToggle=Add("Ctrl+V",a.TogglePaste);
            Add("剪贴板",()=>a.BringPanel(a.ToggleSharing));
            Add("音量",()=>Process.Start("sndvol.exe"));
            Add("文件",()=>a.BringPanel(a.FilesDialog));
            Add("测速",()=>a.BringPanel(a.MeasureNetwork));
            Add("画质",a.QualityMenu);
            Add("断开",()=>a.EndSession(false));
            ClientSize=new Size(pos+4,44);
        }
        Button Add(string text,Action click){
            var b=new Button{Text=text,FlatStyle=FlatStyle.Flat,ForeColor=Color.White,Cursor=Cursors.Hand,TabStop=false};
            b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(77,80,87);
            b.SetBounds(pos,3,58,38);pos+=59;Controls.Add(b);
            b.Click+=delegate{try{click();}catch(Exception ex){MessageBox.Show(ex.Message,"遥映");}};
            return b;
        }
    }
}
