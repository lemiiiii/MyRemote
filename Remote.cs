using System;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Windows.Forms;

partial class MyRemote : Form {
    static string root = AppDomain.CurrentDomain.BaseDirectory;
    static string moon = Path.Combine(root, @"Moonlight\Moonlight.exe");
    string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MyRemote");
    ComboBox host;
    Selector preset, resolution, codec, mode;
    NumericUpDown fps, mbps;
    Label status;
    Color teal = sky;
    bool updating;

    int streamAttempt;

    public static bool LocalAddress(string h) {
        IPAddress ip;
        if (!IPAddress.TryParse(h,out ip) || ip.ToString()!=h) return false;
        var b=ip.GetAddressBytes();
        return b.Length==4 && (b[0]==10 || b[0]==192 && b[1]==168 ||
            b[0]==172 && b[1]>=16 && b[1]<=31 || b[0]==100 && b[1]>=64 && b[1]<=127);
    }
    string Address() {
        string h=host.Text.Trim();
        if (!LocalAddress(h)) throw new Exception("请输入局域网或 Tailscale IPv4 地址，例如 192.168.1.10。");
        return h;
    }
    string StreamArgs() {
        string[] codes={"auto","H.264","HEVC","AV1"}, modes={"borderless","fullscreen","windowed"};
        return String.Format("stream {0} Desktop --resolution {1} --fps {2} --bitrate {3} --video-codec {4} --display-mode {5} --video-decoder auto --no-hdr --no-yuv444 --audio-config stereo --keep-awake --absolute-mouse",
            Address(),resolution.Text,fps.Value,mbps.Value*1000,codes[codec.SelectedIndex],modes[mode.SelectedIndex])+(overlay?" --performance-overlay":"")+(fit?" --game-optimization":" --no-game-optimization");
    }
    void Launch(string args) {
        if (!File.Exists(moon)) throw new Exception("找不到 Moonlight，请重新安装遥映。");
        bool stream=args.StartsWith("stream ",StringComparison.Ordinal);
        if(stream && Running){FocusSession();return;}
        if(stream && fit){
            var bounds=Screen.FromControl(this).Bounds;
            string size=bounds.Width+"x"+bounds.Height;
            if(bounds.Width>=640 && bounds.Height>=480 && bounds.Width<=7680 && bounds.Height<=4320)
                args=System.Text.RegularExpressions.Regex.Replace(args,@" --resolution \d+x\d+"," --resolution "+size);
        }
        var start=new ProcessStartInfo(moon,args){WorkingDirectory=Path.GetDirectoryName(moon),UseShellExecute=false};
        if(stream){
            start.EnvironmentVariables["SDL_VIDEO_MINIMIZE_ON_FOCUS_LOSS"]="0";
            WatchLaunch(false);
        }
        Process p;
        try{p=Process.Start(start);}catch{if(stream)StopLaunchWatch(false);throw;}
        if(!stream){
            p.Dispose();status.Text=args==""?"已打开 Moonlight。":"请在对方电脑点击「本机输入 PIN」，核对并批准配对。";
            return;
        }
        StartSession(p,args);
    }
    void Save() {
        Directory.CreateDirectory(folder);
        File.WriteAllLines(Path.Combine(folder,"hosts.txt"),host.Items.Cast<string>().ToArray());
        status.Text="本机设备列表已更新。";
    }
    T Place<T>(T item,int x,int y,int w,int h) where T:Control {
        item.SetBounds(x,y,w,h); Controls.Add(item); return item;
    }
    Label TextAt(string t,int x,int y,int w,float size) {
        return Place(new Label{Text=t,BackColor=Color.Transparent,ForeColor=size>=13?ink:dim,Font=new Font("Microsoft YaHei UI",size,size>=13?FontStyle.Bold:FontStyle.Regular)},x,y,w,size>=13?34:23);
    }
    void ApplyPreset() {
        int i=preset.SelectedIndex;
        if(i<0||i>5)return;
        updating=true;
        resolution.SelectedIndex=i==3?1:2;
        fps.Value=new[]{60,60,60,30,120,30}[i];
        mbps.Value=new[]{8,30,15,6,50,8}[i];
        codec.SelectedIndex=i==3?0:2;
        updating=false;
    }
    MyRemote(bool test) {
        DoubleBuffered=true;
        Font=new Font("Microsoft YaHei UI",10); ForeColor=ink; BackColor=Color.White;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Text="遥映 "+CurrentVersion; FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(1000,622);
        ButtonAt("远程应用",192,15,108,ChooseApp);
        ButtonAt("文件传输",304,15,108,FilesDialog);
        updateButton=ButtonAt("检查更新",416,15,112,CheckUpdate);
        ButtonAt("本机输入 PIN",533,15,143,delegate{Process.Start("https://localhost:47990/pin");});
        ButtonAt("本机设置",681,15,111,delegate{Process.Start("https://localhost:47990/");});
        ButtonAt("使用指南",797,15,106,delegate{Process.Start(Path.Combine(root,"使用指南.txt"));});
        ButtonAt("更多",908,15,73,delegate{
            var menu=new ContextMenuStrip();
            menu.Items.Add("管理当前会话",null,delegate{SessionMenu();});
            menu.Items.Add("屏幕与虚拟屏管理",null,delegate{ScreenPanel();});
            menu.Items.Add("串流尺寸与跟随模式",null,delegate{DisplaySettings();});
            menu.Items.Add("手机连接指南",null,delegate{PhoneGuide();});
            menu.Items.Add("公网测速（仅供参考）",null,delegate{PublicSpeed();});
            menu.Items.Add("打开 Moonlight",null,delegate{Launch("");});
            menu.Items.Add("网络测速与码率建议",null,delegate{MeasureNetwork();});
            menu.Items.Add("下载 Sunshine",null,delegate{Process.Start("https://github.com/LizardByte/Sunshine/releases");});
            menu.Closed+=delegate{BeginInvoke(new Action(menu.Dispose));};
            menu.Show(this,new Point(816,58));
        });
        targetTitle=TextAt("远程桌面",341,98,419,17);targetTitle.AutoEllipsis=true;
        route=TextAt("手动连接",343,137,408,10);route.ForeColor=sky;
        host=Place(new ComboBox{FlatStyle=FlatStyle.Flat,BackColor=Color.White,ForeColor=ink},352,169,220,32);host.DropDownStyle=ComboBoxStyle.DropDown;host.AccessibleName="远程 IPv4 地址";
        ButtonAt("保存地址",590,161,99,delegate{string h=Address();if(!host.Items.Contains(h))host.Items.Add(h);Save();});
        ButtonAt("移除",694,161,74,delegate{host.Items.Remove(host.Text);host.Text="";Save();});
        connectButton=ButtonAt("连接桌面     →",340,210,240,ConnectDesktop,true);
        ButtonAt("首次配对",590,215,117,delegate{Launch("pair "+Address());});
        speedButton=ButtonAt("网络测速",720,215,117,delegate{MeasureNetwork();});
        TextAt("串流设置",342,317,146,13);
        TextAt("画质预设",343,353,202,10);TextAt("分辨率",566,353,164,10);TextAt("显示方式",771,353,177,10);
        preset=Choice(345,379,198,"云顶 · 均衡","云顶 · 高清","云顶 · 清晰","日常办公","高刷新率","云顶 · 30 帧","自定义");
        resolution=Choice(568,379,180,"1280x720","1920x1080","2560x1440","3840x2160");
        mode=Choice(773,379,172,"无边框","全屏","窗口");mode.SelectedIndex=2;
        TextAt("视频编码",343,430,178,10);TextAt("帧率  FPS",566,430,150,10);rateTitle=TextAt("码率  Mbps",771,430,169,10);
        codec=Choice(345,456,198,"自动协商","H.264","H.265 / HEVC","AV1");
        fps=Number(568,180,10,480);
        mbps=Number(773,172,1,500);
        preset.AccessibleName="画质预设";resolution.AccessibleName="分辨率";mode.AccessibleName="显示方式";
        codec.AccessibleName="视频编码";fps.AccessibleName="帧率";mbps.AccessibleName="码率";
        preset.SelectionChangeCommitted+=delegate{ApplyPreset();};
        EventHandler custom=delegate{if(!updating)preset.SelectedIndex=preset.Items.Length-1;};
        resolution.SelectionChangeCommitted+=custom;fps.ValueChanged+=custom;mbps.ValueChanged+=custom;
        codec.SelectionChangeCommitted+=custom;
        ApplyPreset();
        status=TextAt("已配对的设备可直接连接。新设备需先完成首次配对。",360,528,594,10);status.ForeColor=sky;status.Height=40;
        TextAt("遥映   /   v"+CurrentVersion,55,595,237,9);
        TextAt("Ctrl + Alt + Shift     /     F   切换全屏          Z   释放鼠标          S   性能统计          Q   退出串流",319,592,672,9);
        string path=Path.Combine(folder,"hosts.txt");
        if(!test && File.Exists(path)) {
            try {
                host.Items.AddRange(File.ReadAllLines(path).Where(LocalAddress).ToArray());
                if(host.Items.Count>0)host.SelectedIndex=0;
            } catch(IOException){status.Text="读取地址失败，请手动输入。";}
              catch(UnauthorizedAccessException){status.Text="地址文件不可读，请手动输入。";}
        }
        rateSummary=TextAt("",490,322,256,9);rateSummary.AutoEllipsis=true;
        rateButton=ButtonAt("",752,303,197,RateOptions);
        if(!test)try{strategy=Math.Max(0,Array.IndexOf(rateKeys,File.ReadAllText(Path.Combine(folder,"rate-mode.txt")).Trim()));}
        catch(IOException){}catch(UnauthorizedAccessException){}
        if(!test)try{permit=File.ReadAllText(PermitPath).Trim();}
        catch(IOException){}catch(UnauthorizedAccessException){}
        if(!test)try{
            int saved;
            if(int.TryParse(File.ReadAllText(Path.Combine(folder,"rate-limit.txt")),out saved)&&saved>=1&&saved<=500)mbps.Value=saved;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        RateUI();
        SetupNetwork(test);
        shareButton=ButtonAt("剪贴板",843,215,111,ToggleSharing);
        shareInfo=TextAt("剪贴板未开启",42,374,240,9);
        shareInfo.AutoEllipsis=true;
        devices.Height=222;
        SetupSessions(test);
        host.TextChanged+=delegate{if(share!=null && host.Text.Trim()!=share.PeerIP)StopSharing();if(probe!=null&&host.Text.Trim()!=probe.PeerIP)CancelProbe();};
    }
    async void PublicSpeed(){
        string target=host.Text.Trim();
        status.ForeColor=sky;status.Text="正在测速 · 测量延迟和公网带宽…";
        try{
            long ping=-1;
            if(LocalAddress(target)){
                using(var pinger=new Ping()){
                    var samples=new System.Collections.Generic.List<long>();
                    for(int i=0;i<3;i++){
                        try{var reply=await pinger.SendPingAsync(target,1500);if(reply.Status==IPStatus.Success)samples.Add(reply.RoundtripTime);}catch(Exception){}
                    }
                    if(samples.Count>0)ping=(long)samples.Average();
                }
            }
            double down=0,up=0;
            try{down=await TransferMbps("https://speed.cloudflare.com/__down?bytes=5000000",null);}catch(HttpRequestException){}catch(TaskCanceledException){}
            try{up=await TransferMbps("https://speed.cloudflare.com/__up",new byte[2000000]);}catch(HttpRequestException){}catch(TaskCanceledException){}
            if(IsDisposed)return;
            status.Text="公网测速结束 · 实际串流建议请使用主面板的两端测速。";
            MessageBox.Show(this,"远端延迟  "+(ping<0?"未测到":ping+" ms")+"\n本机公网下载  "+(down>0?down.ToString("0.0")+" Mbps":"未测到")+"\n本机公网上传  "+(up>0?up.ToString("0.0")+" Mbps":"未测到")+"\n\n仅测本机到 Cloudflare 的链路。实际串流建议请使用两端测速。","公网测速");
        }catch(Exception ex){status.ForeColor=Color.Firebrick;status.Text="测速失败 · "+ex.Message;}
    }
    static async Task<double> TransferMbps(string url,byte[] body){
        using(var handler=new HttpClientHandler{UseProxy=true,UseDefaultCredentials=false})
        using(var client=new HttpClient(handler)){client.Timeout=TimeSpan.FromSeconds(20);client.DefaultRequestHeaders.UserAgent.ParseAdd("Yaoying/"+CurrentVersion);var watch=Stopwatch.StartNew();
            if(body==null){using(var response=await client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead)){
                    response.EnsureSuccessStatusCode();using(var input=await response.Content.ReadAsStreamAsync()){
                        var buffer=new byte[65536];long total=0;int n;while((n=await input.ReadAsync(buffer,0,buffer.Length))>0)total+=n;
                        watch.Stop();return total*8d/watch.Elapsed.TotalSeconds/1000000d;
                    }}
            }
            using(var content=new ByteArrayContent(body)){content.Headers.ContentType=new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            using(var response=await client.PostAsync(url,content)){
                response.EnsureSuccessStatusCode();watch.Stop();return body.LongLength*8d/watch.Elapsed.TotalSeconds/1000000d;
            }}
            }
    }
    [STAThread] static int Main(string[] args) {
        Application.EnableVisualStyles();
        if(args.Contains("--check-screens"))return CheckScreens();
        if(args.Contains("--verify-release"))return VerifyPublishedRelease();
        bool test=args.Contains("--self-test");
        using(var u=new MyRemote(test)){
            if(!test){Application.Run(u);return 0;}
            if(!u.NetworkTests())return 6;
            if(!AdaptiveTests())return 16;
            if(!UpdateTests())return 7;
            if(!ClipboardTests())return 10;
            if(!ToolsTests())return 14;
            if(args.Contains("--preview"))u.RenderSample();
            u.host.Text="100.64.0.7";
            if(!File.Exists(moon)||u.StreamArgs()!="stream 100.64.0.7 Desktop --resolution 2560x1440 --fps 60 --bitrate 8000 --video-codec HEVC --display-mode windowed --video-decoder auto --no-hdr --no-yuv444 --audio-config stereo --keep-awake --absolute-mouse --no-game-optimization")return 1;
            if(LocalAddress("8.8.8.8")||LocalAddress("10.0.0.2 --help")||LocalAddress("100.128.0.1")||!LocalAddress("192.168.1.2")||!LocalAddress("172.16.1.3"))return 2;
            u.preset.SelectedIndex=5;u.ApplyPreset();
            if(!u.StreamArgs().Contains("2560x1440 --fps 30 --bitrate 8000 --video-codec HEVC"))return 5;
            foreach(int i in new[]{1,2,3,4}){
                u.preset.SelectedIndex=i;u.ApplyPreset();
                if(!u.StreamArgs().Contains("--bitrate "+new[]{8,30,15,6,50,8}[i]+"000 "))return 4;
            }
            if(!u.StreamArgs().Contains("2560x1440 --fps 120 --bitrate 50000"))return 3;
            u.mbps.Value=25;
            if(RequestedMbps(u.StreamArgs())!=25||StartRate(new Sample{Rtt=12},25,2,60,2)!=8)return 17;
            u.mode.SelectedIndex=1;
            if(!u.StreamArgs().Contains("--display-mode fullscreen"))return 8;
            u.mode.SelectedIndex=2;u.fps.Value=60;u.mbps.Value=12;
            if(u.preset.SelectedIndex!=6||!u.StreamArgs().Contains("--fps 60 --bitrate 12000"))return 9;
            return 0;
        }
    }
}
