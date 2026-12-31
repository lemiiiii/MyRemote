using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MyRemote {
    const int QuickPort=48178, QuickMagic=0x59514231;
    int strategy;
    bool smart{get{return strategy!=3;}}
    bool preparing;
    static readonly string[] rateNames={"智能码率","流畅优先","画质优先","手动码率"};
    static readonly string[] rateKeys={"smart","smooth","quality","manual"};
    Button rateButton;
    Label rateTitle,rateSummary;
    Sharing receiver;
    string permit="";
    string PermitPath{get{return Path.Combine(folder,"rate-peer-v2.txt");}}
    static string PeerKey(Sharing r){
        return r.LocalID+"|"+r.LocalIP+"|"+r.PeerID+"|"+r.PeerIP;
    }
    void ResumeReceiver(){
        if(receiver!=null||permit.Length==0||IsDisposed||Disposing)return;
        try{
            var r=QuickPeer();
            if(r!=null&&r.Valid(inventory)&&PeerKey(r)==permit)ListenQuick(r);
        }catch(Exception){status.Text="未能恢复测速响应。";}
    }
    Sample recent;
    string recentPeer,rateSource="";
    readonly Stopwatch freshness=new Stopwatch();
    void RateUI(){
        rateButton.Text=rateNames[strategy]+(receiver!=null?" · 已授权":"")+"   ▾";
        rateSummary.Text=smart?"连接前按网络质量选取码率":"连接时按填写值请求";
        rateTitle.Text=smart?"码率上限  Mbps":"码率  Mbps";
    }
    void RateOptions(){
        var m=new ContextMenuStrip{Font=Font};
        foreach(int option in new[]{0,1,2,3}){
            var i=new ToolStripMenuItem(rateNames[option]+new[]{" · 平衡清晰度和延迟"," · 多留带宽余量"," · 网络良好时提高画质"," · 使用填写的码率"}[option]){Checked=strategy==option};
            i.Click+=delegate{
                strategy=option;RateUI();
                status.Text="下次新连接生效 · 串流中实时调节由被控端的动态版 Sunshine 负责。";
                try{Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"rate-mode.txt"),rateKeys[strategy]);}
                catch(Exception){status.Text="模式仅本次有效，未能保存设置。";}
            };m.Items.Add(i);
        }
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(permit.Length==0?"被控端 · 允许测速与码率回传":"撤销测速与码率回传授权",null,delegate{EnableReceiver();});
        m.Items.Add("查看测速与动态调节说明",null,delegate{
            MessageBox.Show(this,(String.IsNullOrEmpty(rateSource)?"尚无自动选码记录":rateSource)+
                "\n\n智能模式把填写的码率作为上限，保留分辨率和帧率。可在被控端选择控制设备后允许测速，或使用「网络测速」的最近结果。未测得吞吐量时按延迟保守启动。"+
                "\n\n运行中由动态版 Sunshine 的 NVENC 根据控制通道反馈调节。原版只支持重连改码率。悬浮窗显示主机编码目标和本次请求上限，主面板显示协商视频上限。协议开销和音频会占用部分带宽，实际接收请看「统计」。手动模式只关闭连接前自动选择。","智能码率");
        });
        m.Closed+=delegate{BeginInvoke(new Action(m.Dispose));};
        m.Show(rateButton,0,rateButton.Height);
    }
    void StopReceiver(){
        var r=receiver;if(r==null)return;
        StopLaunchWatch(true);receiver=null;r.Active=false;
        if(r.Listener!=null)r.Listener.Stop();
        if(r.Socket!=null)r.Socket.Close();
        if(!IsDisposed)RateUI();
    }
    Sharing QuickPeer(){
        var p=devices.SelectedItem as Peer;
        var me=inventory==null?null:inventory.Self;
        if(p==null||me==null||!p.Online||host.Text.Trim()!=p.IP||!TailIP(me.IP)||!TailIP(p.IP)||
            String.IsNullOrEmpty(p.ID)||String.IsNullOrEmpty(me.ID)||!OnTunnel(me.IP))return null;
        return new Sharing{PeerIP=p.IP,PeerID=p.ID,LocalIP=me.IP,LocalID=me.ID,Port=QuickPort};
    }
    // A single fixed-size synthetic download. No file, clipboard or command traffic.
    static void ServeSample(TcpClient c){
        c.ReceiveTimeout=1200;c.SendTimeout=1800;
        var io=c.GetStream();
        if(new BinaryReader(io).ReadInt32()!=QuickMagic)return;
        SendSample(new BinaryWriter(io));
    }
    static void SendSample(BinaryWriter w){
        w.Write(QuickMagic);
        byte[] block=new byte[16384];
        for(int i=0;i<64;i++)w.Write(block);
    }
    void EnableReceiver(){
        if(permit.Length!=0){
            StopReceiver();permit="";
            try{File.Delete(PermitPath);status.Text="已撤销自动测速授权。";}
            catch(Exception){status.Text="本次已停止，请删除本地配置 rate-peer-v2.txt 后再重启。";}
            return;
        }
        var r=QuickPeer();
        if(r==null){MessageBox.Show(this,"请先选中在线的 Tailscale 控制设备。");return;}
        if(MessageBox.Show(this,"记住并只允许 "+r.PeerIP+" 测速、传入起始建议和读取当前编码目标及视频上限？每次最多 1 MiB 测试数据。仅监听本机 Tailscale 地址的 TCP 48178，退出或切换设备暂停，再次选中时恢复。可从此菜单撤销。","被控端测速",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        if(!r.Valid(inventory)||r.PeerIP!=host.Text.Trim()||receiver!=null)return;
        try{Directory.CreateDirectory(folder);File.WriteAllText(PermitPath,PeerKey(r));}
        catch(Exception){MessageBox.Show(this,"无法保存授权，未开启测速。");return;}
        permit=PeerKey(r);
        ListenQuick(r);
    }
    async void ListenQuick(Sharing r){
        receiver=r;
        try{
            r.Listener=new TcpListener(IPAddress.Parse(r.LocalIP),QuickPort);
            r.Listener.ExclusiveAddressUse=true;r.Listener.Start(2);
            RateUI();status.Text="已允许 "+r.PeerIP+" 测速与码率回传 · 换设备暂停";
            var throttle=new Stopwatch();
            using(var bridge=new RateMailbox(r.PeerIP))
            while(receiver==r){
                using(var c=await r.Listener.AcceptTcpClientAsync()){
                    if(receiver!=r||((IPEndPoint)c.Client.RemoteEndPoint).Address.ToString()!=r.PeerIP||
                       !r.Valid(inventory)||!OnTunnel(r.LocalIP)||PeerKey(r)!=permit)continue;
                    r.Socket=c;
                    try{
                        int hint=await Task.Run(()=>bridge.Respond(c,throttle));
                        if(hint>0&&receiver==r)WatchLaunch(true,bridge);
                    }catch(IOException){}catch(SocketException){}catch(ObjectDisposedException){}
                    r.Socket=null;
                }
                await Task.Delay(100);
            }
        }catch(Exception){if(receiver==r&&!IsDisposed)status.Text="测速响应已停止，请检查本机网络或端口。";}
        finally{if(receiver==r)StopReceiver();}
    }
    static double ReadSample(TcpClient c){
        c.ReceiveTimeout=1700;
        var io=c.GetStream();
        var watch=Stopwatch.StartNew();
        new BinaryWriter(io).Write(QuickMagic);
        var r=new BinaryReader(io);
        if(r.ReadInt32()!=QuickMagic)return 0;
        var block=new byte[16384];
        int total=0;
        while(total<1048576){
            int n=io.Read(block,0,block.Length);
            if(n<=0)break;
            total+=n;
            if(total>=65536&&watch.ElapsedMilliseconds>=700)break;
        }
        return total>=65536?total*8/Math.Max(1,watch.Elapsed.TotalMilliseconds)/1000:0;
    }
    static async Task<double> QuickDownload(Sharing r){
        if(r==null)return 0;
        try{
            using(var c=new TcpClient(new IPEndPoint(IPAddress.Parse(r.LocalIP),0))){
                var connect=c.ConnectAsync(IPAddress.Parse(r.PeerIP),QuickPort);
                if(await Task.WhenAny(connect,Task.Delay(850))!=connect){
                    c.Close();try{await connect;}catch(Exception){}return 0;
                }
                await connect;
                var read=Task.Run(()=>ReadSample(c));
                if(await Task.WhenAny(read,Task.Delay(1900))==read)return await read;
                c.Close();try{await read;}catch(Exception){}
            }
        }catch(Exception){}
        return 0;
    }
    // An idle peer may need several DERP exchanges before the direct path is usable.
    static bool NeedsWarmup(Peer p){
        return p!=null && p.Online && TailIP(p.IP) && (!p.Active||String.IsNullOrEmpty(p.CurAddr));
    }
    static void WarmPath(string ip){
        try{
            if(!LocalAddress(ip)||!TailIP(ip)||!File.Exists(cli))return;
            using(var p=Process.Start(Cmd("ping --c 4 --timeout 1s "+ip))){
                p.BeginOutputReadLine();p.BeginErrorReadLine();
                if(!p.WaitForExit(5200))p.Kill();
            }
        }catch(Exception){}
    }
    static async Task<Sample> QuickLatency(string ip){
        var times=new System.Collections.Generic.List<double>();
        for(int i=0;i<5;i++){
            try{using(var ping=new Ping()){
                var x=await ping.SendPingAsync(ip,380,new byte[1100]);
                if(x.Status==IPStatus.Success)times.Add(x.RoundtripTime);
            }}catch(Exception){}
            if(i<4)await Task.Delay(55);
        }
        if(times.Count==0)return new Sample{Rtt=-1};
        double jitter=times.Count<2?0:Enumerable.Range(1,times.Count-1).Average(i=>Math.Abs(times[i]-times[i-1]));
        times.Sort();
        return new Sample{Rtt=times[times.Count/2],Jitter=jitter,Missed=5-times.Count};
    }
    static int StartRate(Sample m,int limit,int res,int frames,int codec,int profile=0){
        int rate=m.Down>0?Math.Max(1,Advice(m,res,frames,codec)):8;
        if(profile==1)rate=Math.Max(1,rate*3/4);
        if(profile==2&&m.Down>0&&m.Rtt>=0&&m.Rtt<45&&m.Jitter<=8&&m.Missed==0)
            rate=Math.Max(1,Math.Min(rate*6/5,(int)(m.Down*.80)));
        if(m.Rtt>=180||m.Missed>=2)rate=Math.Min(rate,2);
        else if(m.Rtt>=90||m.Missed==1)rate=Math.Min(rate,4);
        else if(m.Jitter>=18)rate=Math.Min(rate,6);
        return Math.Max(1,Math.Min(limit,rate));
    }
    static int RequestedMbps(string args){
        return int.Parse(System.Text.RegularExpressions.Regex.Match(args,@" --bitrate (\d+)").Groups[1].Value)/1000;
    }
    static string RecoveryArgs(string args,int attempt){
        if(attempt<2)return args;
        var rx=new System.Text.RegularExpressions.Regex(@" --fps (\d+)");
        args=rx.Replace(args,m=>" --fps "+Math.Min(30,int.Parse(m.Groups[1].Value)));
        return System.Text.RegularExpressions.Regex.Replace(args,@" --video-codec [^ ]+"," --video-codec H.264");
    }
    async void PrepareStream(string args,int attempt=0){
        if(preparing||Running)return;
        try{
            string ip=Address(),original=StreamArgs();
            int cap=RequestedMbps(args);
            var r=QuickPeer();
            int ticket=streamAttempt;
            preparing=true;connectButton.Enabled=false;rateButton.Enabled=false;
            if(!smart){
                if(r!=null)await RateRequest(r,cap*1000);
                if(IsDisposed||Running||ticket!=streamAttempt)return;
                if(host.Text.Trim()!=ip||StreamArgs()!=original||r!=null&&!r.Valid(inventory)){status.Text="设备或设置已改变。";return;}
                rateSource="手动选择";Launch(args);return;
            }
            if(r!=null&&(attempt>0||NeedsWarmup(devices.SelectedItem as Peer))){
                status.Text="智能码率 · 等待 Tailscale 建立直连…";
                await Task.Run(()=>WarmPath(ip));
                if(IsDisposed||Running||ticket!=streamAttempt)return;
                if(host.Text.Trim()!=ip||!r.Valid(inventory)){status.Text="设备已变化，已取消连接。";return;}
                RefreshNetwork();
            }
            status.Text="智能码率 · 正在检测延迟、抖动和可用带宽…";
            var m=await QuickLatency(ip);
            if(IsDisposed||Running||ticket!=streamAttempt)return;
            if(host.Text.Trim()!=ip||r!=null&&!r.Valid(inventory)){status.Text="设备已变化，已取消连接。";return;}
            m.Down=await QuickDownload(r);
            if(IsDisposed||Running||ticket!=streamAttempt)return;
            if(host.Text.Trim()!=ip||StreamArgs()!=original||r!=null&&!r.Valid(inventory)){
                status.Text="设备或画质已变化，已取消连接，请重新选择。";return;
            }
            bool cached=m.Down==0&&r!=null&&recent!=null&&recentPeer==r.PeerID&&freshness.Elapsed.TotalMinutes<5;
            if(cached){m.Down=recent.Down;m.Jitter=Math.Max(m.Jitter,recent.Jitter);}
            int rate=StartRate(m,cap,resolution.SelectedIndex,(int)fps.Value,codec.SelectedIndex,strategy);
            if(attempt>0)rate=Math.Min(rate,2);
            bool delivered=r!=null&&await RateRequest(r,rate*1000)!=null;
            if(IsDisposed||Running||ticket!=streamAttempt)return;
            if(host.Text.Trim()!=ip||StreamArgs()!=original||r!=null&&!r.Valid(inventory)){
                status.Text="设备或设置已改变，已取消连接。";return;
            }
            rateSource=(m.Down>0?(cached?"近期测速 ":"实测 ")+m.Down.ToString("F1")+" Mbps":"无吞吐样本，保守估算")+
                (m.Rtt<0?" · 无 Ping 回包":" · "+m.Rtt+" ms · 抖动 "+m.Jitter.ToString("F0")+" ms")+(delivered?" · 建议起始 "+rate+"M":" · 起始由主机决定")+" · 上限 "+cap+"M";
            SessionLog("probe rtt="+m.Rtt+" jitter="+m.Jitter.ToString("F1")+" missed="+(m.Rtt<0?"5":m.Missed.ToString())+"/5 down="+m.Down.ToString("F1")+" cached="+cached+" hint="+rate+" accepted="+delivered+" retry="+attempt);
            Launch(RecoveryArgs(args,attempt));
            if(attempt>=2){lastArgs=args;rateSource="兼容重连 · H.264 / 最高 30 帧 · "+rateSource;}
            rateSummary.Text=(delivered?"起始建议 "+rate+"M":"主机决定起始值")+" · 上限 "+cap+"M";
            status.Text=rateSource;
        }catch(Exception ex){if(!IsDisposed)status.Text="连接未完成 · "+ex.Message;}
        finally{preparing=false;if(!IsDisposed){connectButton.Enabled=true;rateButton.Enabled=true;}}
    }
    static bool AdaptiveTests(){
        if(RequestedMbps("stream 100.64.0.1 Desktop --bitrate 25000")!=25)return false;
        string sample=" --fps 60 --bitrate 25000 --video-codec HEVC --display-mode windowed";
        if(RecoveryArgs(sample,1)!=sample||RecoveryArgs(sample,2)!=" --fps 30 --bitrate 25000 --video-codec H.264 --display-mode windowed"||
           !RecoveryArgs(" --fps 24 --video-codec auto",2).Contains(" --fps 24 "))return false;
        if(!RateLinkTests()||!WindowTests())return false;
        var peer=new Peer{Online=true,TailscaleIPs=new[]{"100.64.0.20"}};
        if(!NeedsWarmup(peer)||NeedsWarmup(null))return false;
        peer.Active=true;peer.CurAddr="direct";
        if(NeedsWarmup(peer))return false;
        peer.CurAddr=null;
        if(!NeedsWarmup(peer))return false;
        if(StartRate(new Sample{Down=100,Rtt=8},50,2,60,2,1)!=22||
           StartRate(new Sample{Down=100,Rtt=8},50,2,60,2,2)!=36||
           StartRate(new Sample{Down=100,Rtt=8},35,2,60,2)!=30||
           StartRate(new Sample{Down=100,Rtt=9},8,2,60,2)!=8||
           StartRate(new Sample{Down=10,Rtt=11},35,2,60,2)!=6||
           StartRate(new Sample{Down=100,Rtt=320},35,2,60,2)!=2||
           StartRate(new Sample{Down=60,Rtt=11,Missed=2},25,2,60,2)!=2||
           StartRate(new Sample{Down=60,Rtt=60,Missed=1},25,2,60,2)!=4||
           StartRate(new Sample{Rtt=-1},35,2,60,2)!=8||
           StartRate(new Sample{Down=.2,Rtt=9},35,2,60,2)!=1||
           StartRate(new Sample{Down=20,Rtt=13,Jitter=25},30,2,60,2)!=6)return false;
        var l=new TcpListener(IPAddress.Loopback,0);
        try{
            l.Start();
            var worker=Task.Run(()=>{using(var c=l.AcceptTcpClient())ServeSample(c);});
            using(var client=new TcpClient()){
                client.Connect((IPEndPoint)l.LocalEndpoint);
                if(ReadSample(client)<=0)return false;
            }
            if(!worker.Wait(3000))return false;
            var r=new Sharing{LocalIP="100.64.0.1",PeerIP="100.64.0.2",PeerID="p",LocalID="l"};
            string key=PeerKey(r);r.PeerID="other";
            if(key==PeerKey(r))return false;
            r.PeerID="p";r.PeerIP="100.64.0.3";
            return key!=PeerKey(r);
        }finally{l.Stop();}
    }
}
