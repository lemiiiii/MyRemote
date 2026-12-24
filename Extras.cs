using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MyRemote {
    bool transferBusy,listing;
    static bool SafeApp(string app){
        return !String.IsNullOrWhiteSpace(app)&&app.Length<=160&&app[0]!='-'&&
            !app.Any(Char.IsControl)&&!app.Contains("\"")&&!app.Contains("\\");
    }
    async void ChooseApp(){
        if(Running){MessageBox.Show(this,"请先结束当前串流再切换应用。");return;}
        if(listing)return;
        string ip=Address();listing=true;
        status.Text="正在读取 Sunshine 已发布的应用…";
        try{
            var start=new ProcessStartInfo(moon,"list "+ip){WorkingDirectory=Path.GetDirectoryName(moon),UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8};
            using(var p=Process.Start(start)){
                var output=p.StandardOutput.ReadToEndAsync();p.BeginErrorReadLine();
                if(!await Task.Run(()=>p.WaitForExit(18000))){p.Kill();throw new TimeoutException();}
                if(p.ExitCode!=0)throw new IOException();
                var apps=(await output).Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Where(SafeApp).Distinct().Take(128).ToArray();
                if(IsDisposed||host.Text.Trim()!=ip||Running)return;
                if(apps.Length==0)throw new IOException();
                status.Text="选择要串流的应用 · "+ip;
                var m=new ContextMenuStrip{Font=Font};
                foreach(string app in apps){
                    m.Items.Add(app.Replace("&","&&"),null,delegate{
                        try{
                            if(ip!=Address()||Running)return;
                            PrepareStream(StreamArgs().Replace(" Desktop "," \""+app+"\" "));
                        }catch(Exception ex){status.Text=ex.Message;}
                    });
                }
                m.Closed+=delegate{BeginInvoke(new Action(m.Dispose));};m.Show(this,new Point(192,60));
            }
        }catch(Exception){if(!IsDisposed)status.Text="无法获取应用。请确认配对，并在对方 Sunshine 的 Applications 中添加应用。";}
        finally{listing=false;}
    }
    void DisplaySettings(){
        var m=new ContextMenuStrip{Font=Font};
        var follow=new ToolStripMenuItem("连接时跟随遥映所在屏幕分辨率"){Checked=fit,CheckOnClick=true};
        follow.CheckedChanged+=delegate{
            fit=follow.Checked;
            if(fit)MessageBox.Show(this,"本次运行中，串流请求将使用遥映所在屏幕的尺寸。\n要让被控端已有的实体屏或虚拟屏跟随变化，请在被控端 Sunshine 的 Audio/Video 中设置设备配置为 verify_only、分辨率为 auto。请先确认屏幕支持目标分辨率。");
        };
        m.Items.Add(follow);
        foreach(var screen in Screen.AllScreens){
            string res=screen.Bounds.Width+"x"+screen.Bounds.Height;
            int i=Array.IndexOf(resolution.Items,res);
            var row=m.Items.Add(screen.DeviceName+" · "+res+"   采用此分辨率",null,delegate{if(i>=0){fit=false;resolution.SelectedIndex=i;preset.SelectedIndex=6;}});
            row.Enabled=i>=0;
        }
        m.Items.Add("管理活动屏幕与虚拟屏 · 试用分辨率",null,delegate{ScreenPanel();});
        m.Items.Add("Windows 显示设置 · 管理已安装的虚拟屏",null,delegate{Process.Start("ms-settings:display");});
        m.Items.Add("Sunshine · 本机采集屏幕与自动分辨率",null,delegate{Process.Start("https://localhost:47990/config");});
        m.Closed+=delegate{BeginInvoke(new Action(m.Dispose));};m.Show(this,new Point(490,58));
    }
    void PhoneGuide(){
        var m=new ContextMenuStrip{Font=Font};
        m.Items.Add("在文件夹中查看 Android 连接助手",null,delegate{
            var page=Path.Combine(root,"Yaoying-Android.html");
            if(File.Exists(page))Process.Start("explorer.exe","/select,"+QPath(page));
        });
        m.Items.Add("下载遥映 Android 非 Root 版",null,delegate{Process.Start(Releases+"download/v0.12.0/Yaoying-Android-0.12.0.apk");});
        m.Items.Add("手机安装 Moonlight（Android）",null,delegate{Process.Start("https://moonlight-stream.org/");});
        m.Items.Add("手机安装 Tailscale",null,delegate{Process.Start("https://tailscale.com/download/android");});
        string ip=inventory==null||inventory.Self==null?null:inventory.Self.IP;
        m.Items.Add("如何连接本机",null,delegate{MessageBox.Show(this,"手机与本机加入获准的 Tailscale 网络。\n手机遥映或 Moonlight 手动添加 "+(ip??"本机 Tailscale 地址")+"，点击设备。\n在本机「本机输入 PIN」完成首次配对，再从手机启动 Desktop。\n手机端支持触摸控制，独立安装后需重新配对。","手机连接");});
        m.Closed+=delegate{BeginInvoke(new Action(m.Dispose));};m.Show(this,new Point(620,58));
    }
    static bool ToolsTests(){
        if(System.Runtime.InteropServices.Marshal.SizeOf(typeof(DisplayMode))!=220)return false;
        if(QPath(@"E:\Test Folder\1.txt")!="\"E:\\Test Folder\\1.txt\"")return false;
        for(int mask=0;mask<64;mask++){
            if(CanPaste((mask&1)!=0,(mask&2)!=0,(mask&4)!=0,(mask&8)!=0,(mask&16)!=0,(mask&32)!=0)!=(mask==31))return false;
        }
        if(Estimate(20,20,4,0)!=15||Estimate(15,20,0,15)!=18||Estimate(8,8,0,18)!=8)return false;
        if(!SafeApp("云顶 2")||SafeApp("-v")||SafeApp("A\" B")||SafeApp("a\\"))return false;
        if(Advice(new Sample{Down=100},2,60,2)!=30||Advice(new Sample{Down=1},2,60,2)!=0)return false;
        var l=new TcpListener(IPAddress.Loopback,0);l.Start();
        try{
            using(var a=new TcpClient("127.0.0.1",((IPEndPoint)l.LocalEndpoint).Port))
            using(var b=l.AcceptTcpClient()){
                var worker=Task.Run(()=>ProbeWire(b,false));
                var x=ProbeWire(a,true);var y=worker.GetAwaiter().GetResult();
                return x.Down>0 && x.Up>0 && x.Down==y.Down && x.Up==y.Up && x.Rtt==y.Rtt && x.Jitter==y.Jitter;
            }
        }finally{l.Stop();}
    }
    static string QPath(string path){
        if(!Path.IsPathRooted(path)||path.Contains("\"")||path.Any(Char.IsControl))throw new IOException();
        return "\""+path+(path.EndsWith("\\")?"\\":"")+"\"";
    }
    void FilesDialog(){
        if(transferBusy){MessageBox.Show(this,"已有文件传输正在进行。");return;}
        if(!File.Exists(cli))throw new IOException("请安装 Tailscale 并允许 Taildrop。");
        var peer=devices.SelectedItem as Peer;
        bool send=peer!=null&&peer.Online&&TailIP(peer.IP)&&!String.IsNullOrEmpty(peer.ID);
        using(var f=new Form{Text="遥映 · 文件传输",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(500,220),
            FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,Font=Font,BackColor=paper,AllowDrop=send}){
            var info=new Label{Text=send?"发往  "+peer.Name+"   "+peer.IP+"\n将文件拖入此处，或点击「选择文件」。":"请先选择在线设备才能发送文件。",UseMnemonic=false,TextAlign=ContentAlignment.MiddleCenter,BackColor=field};
            info.SetBounds(18,16,464,80);
            var progress=new ProgressBar();progress.SetBounds(18,106,464,7);
            var choose=new Button{Text="选择文件",Enabled=send};
            var receive=new Button{Text="接收至文件夹"};
            choose.SetBounds(18,126,224,38);receive.SetBounds(258,126,224,38);
            var note=new Label{Text="使用 Taildrop，需同一账号且网络已允许。接收时同名文件自动改名。",Font=new Font(Font.FontFamily,9),ForeColor=dim};
            note.SetBounds(18,179,464,30);
            f.Controls.AddRange(new Control[]{info,choose,receive,progress,note});
            f.FormClosing+=delegate(object sender,FormClosingEventArgs e){if(transferBusy && e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
            Func<string[],string,Task> run=async (files,destination)=>{
                if(transferBusy)return;
                bool inbound=destination!=null;
                if(!inbound){
                    if(!send||files==null||files.Length==0||files.Any(x=>!File.Exists(x))){info.Text="请选择普通文件。";return;}
                    if(MessageBox.Show(f,"发送 "+files.Length+" 个文件到 "+peer.Name+"（"+peer.IP+"）？\n"+String.Join("\n",files.Take(4).Select(Path.GetFileName)),"确认发送",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                }
                transferBusy=true;choose.Enabled=receive.Enabled=false;
                try{
                    int count=inbound?1:files.Length;
                    progress.Maximum=count;progress.Value=0;
                    for(int i=0;i<count;i++){
                        if(!inbound && (inventory==null||inventory.Peer==null||!inventory.Peer.Values.Any(x=>x.Online&&x.ID==peer.ID&&x.IP==peer.IP)))throw new IOException();
                        info.Text=inbound?"正在取出本机 Taildrop 收件箱中的全部文件…":"发送中 "+(i+1)+" / "+count+"\n"+Path.GetFileName(files[i]);
                        var cmd=Cmd(inbound?"file get --conflict=rename "+QPath(destination):"file cp --update-interval=0s "+QPath(files[i])+" "+peer.IP+":");
                        using(var p=Process.Start(cmd)){
                            p.BeginOutputReadLine();p.BeginErrorReadLine();
                            progress.Style=ProgressBarStyle.Marquee;
                            await Task.Run(()=>p.WaitForExit());
                            if(p.ExitCode!=0)throw new IOException();
                        }
                        progress.Style=ProgressBarStyle.Continuous;progress.Value=i+1;
                    }
                    info.Text=inbound?"已检查收件箱，文件保存到\n"+destination:"发送完成 · "+count+" 个文件";
                }catch(Exception){info.Text="传输未完成，请检查 Taildrop 权限和对方在线状态。";}
                finally{transferBusy=false;choose.Enabled=send;receive.Enabled=true;progress.Style=ProgressBarStyle.Continuous;}
            };
            choose.Click+=async delegate{using(var d=new OpenFileDialog{Multiselect=true})if(d.ShowDialog(f)==DialogResult.OK)await run(d.FileNames,null);};
            receive.Click+=async delegate{using(var d=new FolderBrowserDialog{Description="选择文件夹，接收本机 Taildrop 收件箱中的全部文件"})if(d.ShowDialog(f)==DialogResult.OK)await run(null,d.SelectedPath);};
            f.DragEnter+=delegate(object sender,DragEventArgs e){if(!transferBusy&&e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
            f.DragDrop+=async delegate(object sender,DragEventArgs e){await run(e.Data.GetData(DataFormats.FileDrop) as string[],null);};
            f.ShowDialog(this);
        }
    }
}
