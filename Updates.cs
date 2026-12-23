using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyProduct("遥映")]
[assembly: System.Reflection.AssemblyTitle("遥映")]
[assembly: System.Reflection.AssemblyDescription("遥映 · 远程桌面")]
[assembly: System.Reflection.AssemblyVersion(MyRemote.CurrentVersion)]
partial class MyRemote {
    internal const string CurrentVersion="0.11.0";
    const string Releases="https://github.com/lemiiiii/MyRemote/releases/";
    const string Metadata=Releases+"latest/download/update.json";
    Button updateButton;

    public sealed class ReleaseInfo {
        public string version {get;set;}
        public string sha256 {get;set;}
        public long size {get;set;}
        public string Filename(){return "MyRemote-"+version+"-Setup-x64.exe";}
        public string Url(){return Releases+"download/v"+version+"/"+Filename();}
    }
    static ReleaseInfo ReadManifest(string json){
        var r=new JavaScriptSerializer{MaxJsonLength=8192}.Deserialize<ReleaseInfo>(json);
        if(r==null||!Regex.IsMatch(r.version??"",@"\A[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}\z")||
           !Regex.IsMatch(r.sha256??"",@"\A[0-9a-fA-F]{64}\z")||r.size<1||r.size>256*1024*1024)
            throw new InvalidDataException("版本信息无效，未安装。");
        return r;
    }
    static void Validate(Stream f,ReleaseInfo r){
        using(var sha=SHA256.Create()){
            if(f.Length!=r.size||!String.Equals(BitConverter.ToString(sha.ComputeHash(f)).Replace("-",""),
                r.sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("安装包校验失败，未安装。");
        }
    }
    static async Task Fetch(string url,Stream output,long limit,CancellationToken token,IProgress<int> progress){
        using(var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false})){
            client.DefaultRequestHeaders.UserAgent.ParseAdd("MyRemote/"+CurrentVersion);
            client.DefaultRequestHeaders.CacheControl=new System.Net.Http.Headers.CacheControlHeaderValue{NoCache=true};
            var uri=new Uri(url);
            for(int i=0;i<6;i++){
                if(uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo!=""||
                   (uri.Host!="github.com"&&uri.Host!="release-assets.githubusercontent.com"&&uri.Host!="objects.githubusercontent.com"))
                    throw new InvalidDataException("下载地址不是受信任的 GitHub 地址。");
                using(var res=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false)){
                    if((int)res.StatusCode>=300&&(int)res.StatusCode<400&&res.Headers.Location!=null){
                        uri=new Uri(uri,res.Headers.Location);continue;
                    }
                    res.EnsureSuccessStatusCode();
                    if(res.Content.Headers.ContentLength>limit)throw new InvalidDataException("更新文件超出预期大小。");
                    using(var input=await res.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using(token.Register(()=>input.Dispose())){
                        var buf=new byte[65536];int count,last=-1;
                        while((count=await input.ReadAsync(buf,0,buf.Length,token).ConfigureAwait(false))>0){
                            if(output.Position+count>limit)throw new InvalidDataException("更新文件超出预期大小。");
                            await output.WriteAsync(buf,0,count,token).ConfigureAwait(false);
                            int percent=(int)(100*output.Position/limit);
                            if(progress!=null&&last!=percent){last=percent;progress.Report(percent);}
                        }
                    }
                    return;
                }
            }
            throw new InvalidDataException("下载重定向次数过多。");
        }
    }
    static async Task<ReleaseInfo> Latest(){
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        using(var stream=new MemoryStream())
        using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(25))){
            await Fetch(Metadata,stream,8192,timeout.Token,null).ConfigureAwait(false);
            stream.Position=0;
            using(var reader=new StreamReader(stream))return ReadManifest(reader.ReadToEnd());
        }
    }
    static async Task Download(ReleaseInfo r,Stream output,IProgress<int> progress){
        using(var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(6))){
            await Fetch(r.Url(),output,r.size,timeout.Token,progress).ConfigureAwait(false);
            output.Position=0;Validate(output,r);
        }
    }
    async void CheckUpdate(){
        if(Running||transferBusy||probe!=null||share!=null){MessageBox.Show(this,"请先断开串流并结束共享、文件传输和测速。");return;}
        updateButton.Enabled=false;updateButton.Text="检查中…";
        try{
            var r=await Latest();
            if(IsDisposed)return;
            if(new Version(r.version)<=new Version(CurrentVersion)){
                status.Text="当前已是最新版本 "+CurrentVersion+"。";
                MessageBox.Show(this,"当前已经是最新版本「遥映 "+CurrentVersion+"」。","检查更新",MessageBoxButtons.OK,MessageBoxIcon.Information);
                return;
            }
            if(MessageBox.Show(this,"发现遥映 "+r.version+"（"+(r.size/1048576.0).ToString("0.0")+" MB）。\n将下载、校验并安装到当前路径：\n"+AppDomain.CurrentDomain.BaseDirectory+"\n\n是否现在更新？",
                "发现新版本",MessageBoxButtons.YesNo,MessageBoxIcon.Information)!=DialogResult.Yes)return;
            var dir=Directory.CreateDirectory(Path.Combine(folder,"Updates",Guid.NewGuid().ToString("N")));
            var file=Path.Combine(dir.FullName,r.Filename());
            var progress=new Progress<int>(n=>{if(!IsDisposed&&!updateButton.Enabled)updateButton.Text=n+"%";});
            using(var f=new FileStream(file,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
                await Download(r,f,progress);
            if(IsDisposed)return;
            using(var f=File.OpenRead(file))Validate(f,r);
            if(Running||transferBusy||probe!=null||share!=null)throw new InvalidDataException("请结束会话后重新更新。");
            InstallAndRestart(file);
        }catch(Exception ex){
            if(IsDisposed)return;
            status.Text=ex is InvalidDataException?ex.Message:"更新未完成，当前版本仍可使用。";
            if(MessageBox.Show(this,status.Text+"\n是否在浏览器打开 GitHub 发布页？","检查更新",
                MessageBoxButtons.YesNo,MessageBoxIcon.Information)==DialogResult.Yes){
                try{Process.Start(Releases+"latest");}catch{status.Text=Releases+"latest";}
            }
        }finally{if(!IsDisposed){updateButton.Enabled=true;updateButton.Text="检查更新";}}
    }
    void InstallAndRestart(string installer){
        string script=Path.Combine(Path.GetDirectoryName(installer),"install-update.cmd");
        string exe=Application.ExecutablePath;
        string installDir=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        Func<string,string> q=delegate(string s){return "\""+s+"\"";};
        File.WriteAllText(script,"@echo off\r\n"+
            "timeout /t 2 /nobreak >nul\r\n"+
            "start /wait \"\" "+q(installer)+" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /DIR="+q(installDir)+"\r\n"+
            "start \"\" "+q(exe)+"\r\n",System.Text.Encoding.Default);
        Process.Start(new ProcessStartInfo("cmd.exe","/c "+q(script)){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(installer)});
        status.Text="更新包已准备，遥映即将关闭并重新打开…";
        BeginInvoke(new Action(delegate{Close();}));
    }
    // Read-only end-to-end release verification. Never runs the downloaded binary.
    static int VerifyPublishedRelease(){
        try{
            var r=Latest().GetAwaiter().GetResult();
            if(r.version!=CurrentVersion)return 11;
            using(var m=new MemoryStream())Download(r,m,null).GetAwaiter().GetResult();
            return 0;
        }catch(InvalidDataException){return 12;}catch(Exception){return 13;}
    }
    static bool UpdateTests(){
        var r=ReadManifest("{\"version\":\"0.12.0\",\"size\":3,\"sha256\":\"ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad\"}");
        if(new Version(r.version)<=new Version("0.11.0")||!r.Url().EndsWith("/v0.12.0/MyRemote-0.12.0-Setup-x64.exe"))return false;
        Validate(new MemoryStream(new byte[]{97,98,99}),r);
        try{Validate(new MemoryStream(new byte[]{97,98,100}),r);return false;}catch(InvalidDataException){}
        try{ReadManifest("{\"version\":\"../other\"}");return false;}catch(InvalidDataException){}
        return true;
    }
}
