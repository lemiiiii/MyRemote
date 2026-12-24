using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;

partial class MyRemote {
    // Only the local Tailscale daemon's inventory is used. No subnet probing.
    public class Peer {
        public string ID {get;set;}
        public string HostName {get;set;}
        public string[] TailscaleIPs {get;set;}
        public bool Online {get;set;}
        public bool Active {get;set;}
        public string CurAddr {get;set;}
        public string PeerRelay {get;set;}
        public string Relay {get;set;}
        public string IP {get{return (TailscaleIPs??new string[0]).FirstOrDefault(LocalAddress);}}
        public string Name {get{return String.IsNullOrWhiteSpace(HostName)?IP:HostName;}}
        public string PathLabel {
            get {
                if(!Online)return "离线";
                if(!Active)return "在线 · 路径待确认";
                if(!String.IsNullOrEmpty(CurAddr))return "在线 · 直连";
                if(!String.IsNullOrEmpty(PeerRelay))return "在线 · 设备中继";
                return String.IsNullOrEmpty(Relay)?"在线 · 路径待确认":"在线 · DERP 中继";
            }
        }
    }
    public class NetworkState {
        public string BackendState {get;set;}
        public Peer Self {get;set;}
        public Dictionary<string,Peer> Peer {get;set;}
    }
    static string cli {
        get {
            var service=Microsoft.Win32.Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\Tailscale","ImagePath",null) as string;
            if(!String.IsNullOrWhiteSpace(service)){
                string exe=service.Trim().Trim('"');
                if(Path.IsPathRooted(exe)&&String.Equals(Path.GetFileName(exe),"tailscaled.exe",StringComparison.OrdinalIgnoreCase))
                    return Path.Combine(Path.GetDirectoryName(exe),"tailscale.exe");
            }
            return Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432")??
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"Tailscale\tailscale.exe");
        }
    }
    readonly Timer poll=new Timer{Interval=12000};
    ListBox devices;
    Label targetTitle,route,networkState,localName,empty;
    Button login;
    string backend="",lastDevice="";
    bool reading,loggingIn,updatingList;
    bool initialChoice=true;
    void SetupNetwork(bool test){
        Sidebar();
        devices.SelectedIndexChanged+=delegate{
            if(updatingList)return;
            var p=devices.SelectedItem as Peer;
            if(p!=null){host.Text=p.IP;UpdateTarget();}
        };
        devices.MouseDoubleClick+=delegate(object sender,MouseEventArgs e){
            if(devices.IndexFromPoint(e.Location)<0)return;
            try{ConnectDesktop();}catch(Exception ex){status.Text=ex.Message;status.ForeColor=Color.Firebrick;}
        };
        targetTitle.UseMnemonic=false;
        host.TextChanged+=delegate{
            if(receiver!=null && receiver.PeerIP!=host.Text.Trim())StopReceiver();
            if(!updatingList){initialChoice=false;UpdateTarget();}
        };
        if(test)return;
        try{
            var file=Path.Combine(folder,"last-device.txt");
            if(File.Exists(file))lastDevice=File.ReadAllText(file).Trim();
        }catch(IOException){}catch(UnauthorizedAccessException){}
        poll.Tick+=delegate{RefreshNetwork();};
        Shown+=delegate{poll.Start();RefreshNetwork();};
        FormClosed+=delegate{poll.Dispose();};
    }
    void UpdateTarget(){
        var p=devices.Items.Cast<Peer>().FirstOrDefault(x=>x.IP==host.Text.Trim());
        updatingList=true;devices.SelectedItem=p;updatingList=false;
        targetTitle.Text=p==null?"远程桌面":p.Name;
        route.Text=p==null?"手动连接":p.PathLabel;
        ResumeReceiver();
    }
    void ConnectDesktop(){
        if(Running){SessionMenu();return;}
        var p=devices.SelectedItem as Peer;
        if(p!=null&&!p.Online)throw new Exception("设备显示离线，请检查对方组网状态后刷新。");
        PrepareStream(StreamArgs());
        if(p==null)return;
        try{
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder,"last-device.txt"),p.IP);
        }catch(IOException){status.Text="正在启动串流，未能记住目标地址。";}
         catch(UnauthorizedAccessException){status.Text="正在启动串流，未能记住目标地址。";}
    }
    static NetworkState Parse(string data){
        return new JavaScriptSerializer{MaxJsonLength=8388608}.Deserialize<NetworkState>(data);
    }
    void DisplayNetwork(NetworkState s){
        CheckPeer(s);
        backend=s.BackendState??"Unknown";
        bool online=backend=="Running";
        login.Enabled=!loggingIn;
        login.Text=online?"管理设备":backend=="Missing"?"获取组网组件":backend=="Stopped"?"连接网络":"登录网络";
        localName.Text=s.Self==null?"可使用右侧手动连接":s.Self.Name+"   "+s.Self.IP;
        networkState.Text="Tailscale   ·   "+(online?"已连接":backend=="Missing"?"未安装":backend=="Stopped"?"未连接":
            backend=="NeedsLogin"?"未登录":backend=="NeedsMachineAuth"?"等待管理员批准":backend=="Starting"?"正在连接":"状态不可用");
        if(backend=="NeedsMachineAuth")login.Text="管理设备";
        if(backend=="Starting"||backend=="Error")login.Enabled=false;
        var peers=(s.Peer??new Dictionary<string,Peer>()).Values.Where(p=>online&&p!=null&&p.IP!=null&&
            (s.Self==null||s.Self.IP!=p.IP)).OrderByDescending(p=>p.Online).ThenBy(p=>p.Name).ToArray();
        int top=devices.TopIndex;
        devices.BeginUpdate();updatingList=true;
        devices.Items.Clear();devices.Items.AddRange(peers);
        if(top>0&&top<peers.Length)devices.TopIndex=top;
        if(online&&initialChoice&&peers.Length>0){
            if(peers.Any(p=>p.IP==lastDevice))host.Text=lastDevice;
            else if(host.Text==""&&peers.Count(p=>p.Online)==1)host.Text=peers.First(p=>p.Online).IP;
            initialChoice=false;
            lastDevice="";
        }
        updatingList=false;UpdateTarget();devices.EndUpdate();
        empty.Visible=peers.Length==0;
        empty.Text=online?"暂无可见设备。请确认两台电脑已加入同一获准网络。":
            backend=="Missing"?"获准后在两端安装 Tailscale，再回到这里登录。局域网可直接填写地址。":
            "连接网络后，这里将显示可访问的设备。";
    }
    static ProcessStartInfo Cmd(string args){
        return new ProcessStartInfo(cli,args){UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8};
    }
    static NetworkState ReadNetwork(){
        if(!File.Exists(cli))return new NetworkState{BackendState="Missing"};
        using(var p=Process.Start(Cmd("status --json"))){
            var data=p.StandardOutput.ReadToEndAsync();p.BeginErrorReadLine();
            if(!p.WaitForExit(5000)){p.Kill();throw new TimeoutException();}
            return Parse(data.Result);
        }
    }
    async void RefreshNetwork(){
        if(reading||IsDisposed)return;
        reading=true;
        try{
            var state=await Task.Run(()=>ReadNetwork());
            if(!IsDisposed)DisplayNetwork(state);
        }catch(Exception){if(!IsDisposed)DisplayNetwork(new NetworkState{BackendState="Error"});}
        finally{reading=false;}
    }
    static bool OfficialLogin(string url){
        return System.Text.RegularExpressions.Regex.IsMatch(url,@"\Ahttps://login\.tailscale\.com/a/[A-Za-z0-9_-]+\z");
    }
    async void LoginNetwork(){
        if(loggingIn)return;
        try{
            if(backend=="Missing"){Process.Start("https://tailscale.com/download/windows");return;}
            if(backend=="Running"||backend=="NeedsMachineAuth"){Process.Start("https://login.tailscale.com/admin/machines");return;}
            if(backend!="Stopped"&&backend!="NeedsLogin"){RefreshNetwork();return;}
            loggingIn=true;login.Enabled=false;status.ForeColor=teal;
            status.Text="正在连接获准网络，请在官方浏览器页面完成登录。";
            using(var p=Process.Start(Cmd("up --json --timeout=2m"))){
                p.BeginErrorReadLine();
                bool opened=false;string line;
                while((line=await p.StandardOutput.ReadLineAsync())!=null){
                    if(IsDisposed)return;
                    var m=System.Text.RegularExpressions.Regex.Match(line,"\"AuthURL\"\\s*:\\s*\"([^\"]+)\"");
                    if(!opened&&m.Success&&OfficialLogin(m.Groups[1].Value)){
                        Process.Start(m.Groups[1].Value);opened=true;
                    }
                }
                await Task.Run(()=>p.WaitForExit());
                if(!IsDisposed)status.Text=p.ExitCode==0?"网络已连接，请选择设备。":"连接未完成，请检查 Tailscale 客户端的登录或审批提示。";
            }
        }catch(Exception){if(!IsDisposed)status.Text="无法打开登录入口，请检查组网组件和浏览器。";}
        finally{loggingIn=false;if(!IsDisposed){login.Enabled=true;RefreshNetwork();}}
    }
    void RenderSample(){
        var s=new NetworkState{BackendState="Running",Self=new Peer{HostName="Office",TailscaleIPs=new[]{"100.70.0.1"}},
            Peer=new Dictionary<string,Peer>{{"home",new Peer{HostName="家里的电脑",TailscaleIPs=new[]{"100.70.0.2"},Online=true}}}};
        s.Peer["home"].Active=true;s.Peer["home"].CurAddr="example";DisplayNetwork(s);devices.SelectedIndex=0;
        ShowInTaskbar=false;Opacity=0;Show();Refresh();
        VerifyButtonPaint();
        using(var sampleBar=new SessionBar(this))
        using(var picture=new Bitmap(sampleBar.Width,sampleBar.Height)){
            sampleBar.Caption.Text="00:08:24 · 23ms\n直连 · 目标 16.4 / 上限 25M";
            sampleBar.ShowInTaskbar=false;sampleBar.Opacity=0;sampleBar.Show();sampleBar.Refresh();
            sampleBar.DrawToBitmap(picture,new Rectangle(Point.Empty,picture.Size));
            picture.Save(Path.Combine(root,"toolbar.png"));
            sampleBar.Hide();
        }
        using(var bmp=new Bitmap(Width,Height)){
            DrawToBitmap(bmp,new Rectangle(0,0,Width,Height));
            bmp.Save(Path.Combine(root,"preview.png"));
        }
        Hide();
    }
    bool NetworkTests(){
        var s=Parse("{\"BackendState\":\"Running\",\"Self\":{\"HostName\":\"Office\",\"TailscaleIPs\":[\"100.70.0.1\"]},\"Peer\":{\"a\":{\"HostName\":\"Home\",\"TailscaleIPs\":[\"fd00::1\",\"100.70.0.2\"],\"Online\":true,\"Relay\":\"hkg\"},\"b\":{\"HostName\":\"Other\",\"TailscaleIPs\":[\"100.70.0.3\"]}}}");
        DisplayNetwork(s);
        if(devices.SelectedIndex!=0)return false;
        if(host.Text!="100.70.0.2"||devices.Items.Count!=2||!route.Text.Contains("待确认"))return false;
        s.Peer["a"].Active=true;DisplayNetwork(s);
        if(!route.Text.Contains("DERP"))return false;
        s.Peer["a"].CurAddr="local";DisplayNetwork(s);
        if(!route.Text.Contains("直连")||!StreamArgs().Contains("100.70.0.2 Desktop"))return false;
        devices.SelectedIndex=1;
        if(route.Text!="离线")return false;
        DisplayNetwork(new NetworkState{BackendState="Missing"});
        if(devices.Items.Count!=0||!OfficialLogin("https://login.tailscale.com/a/test")||OfficialLogin("https://example.org/a/test"))return false;
        host.Text="";lastDevice="100.70.0.2";initialChoice=true;DisplayNetwork(s);
        if(host.Text!="100.70.0.2")return false;
        host.Text="192.168.1.11";DisplayNetwork(s);
        return host.Text=="192.168.1.11"&&devices.SelectedIndex<0;
    }
}

