using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MyRemote {
    const int ClipPort=48176, MaxBytes=16*1024*1024, MaxPixels=12000000;
    const int Magic=0x594D4301;
    static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
    Button shareButton;
    Label shareInfo;
    Process streamProcess;
    string streamAddress;
    NetworkState inventory;
    Sharing share;

    sealed class Sharing {
        public string LocalIP,PeerIP,PeerID,LocalID;
        public Process Stream;
        public TcpListener Listener;
        public TcpClient Socket;
        public Timer Watch;
        public int Port=ClipPort;
        public bool Active=true,Ready;
        public uint? Requested;
        public IntPtr Destination;
        public Stopwatch PasteClock;
        public bool Valid(NetworkState s){
            return s!=null && s.BackendState=="Running" && s.Self!=null &&
                s.Self.IP==LocalIP && s.Self.ID==LocalID && s.Peer!=null &&
                s.Peer.Values.Any(x=>x!=null && x.ID==PeerID && x.IP==PeerIP && x.Online);
        }
    }
    void CheckPeer(NetworkState s){
        inventory=s;
        if(probe!=null && !probe.Valid(s))CancelProbe();
        if(share!=null && !share.Valid(s)) StopSharing("设备状态变化，已停止共享");
    }
    void StopSharing(string message="剪贴板未开启"){
        var x=share;
        if(x==null)return;
        share=null;
        x.Active=false;
        x.Watch.Dispose();
        if(x.Listener!=null)x.Listener.Stop();
        if(x.Socket!=null)x.Socket.Close();
        shareButton.Text="剪贴板";
        shareInfo.Text=message;
    }
    static bool TailIP(string ip){
        IPAddress a;
        if(!IPAddress.TryParse(ip,out a))return false;
        var b=a.GetAddressBytes();
        return b.Length==4 && b[0]==100 && b[1]>=64 && b[1]<128;
    }
    static bool OnTunnel(string ip){
        return NetworkInterface.GetAllNetworkInterfaces().Any(n=>n.OperationalStatus==OperationalStatus.Up &&
            (n.Name+" "+n.Description).IndexOf("Tailscale",StringComparison.OrdinalIgnoreCase)>=0 &&
            n.GetIPProperties().UnicastAddresses.Any(a=>a.Address.ToString()==ip));
    }
    void ToggleSharing(){
        if(share!=null){StopSharing();return;}
        var peer=devices.SelectedItem as Peer;
        var me=inventory==null?null:inventory.Self;
        if(peer==null || me==null || !TailIP(peer.IP) || !TailIP(me.IP) ||
           String.IsNullOrEmpty(peer.ID)||String.IsNullOrEmpty(me.ID)||!peer.Online || !OnTunnel(me.IP))
            throw new Exception("剪贴板需要双方使用 Tailscale，请先选择列表中的在线设备。");
        var stream=streamProcess;
        if(stream!=null && stream.HasExited)stream=null;
        if(stream!=null && streamAddress!=peer.IP)throw new Exception("请选择当前串流设备。");
        var s=new Sharing{LocalIP=me.IP,LocalID=me.ID,PeerID=peer.ID,PeerIP=peer.IP,Stream=stream,Watch=new Timer{Interval=500}};
        string role=stream!=null?"控制端 · 请确认已看到对方桌面，再从远程桌面开启对端共享。":"被控端 · 仅在对方已通过遥映连接本机时允许共享。";
        if(MessageBox.Show(this,role+"\n\n仅与 "+peer.Name+"（"+peer.IP+"）双向共享新复制的文字和图片，包括可能含有的敏感内容。请遵守公司规定。\n\n两端须在 90 秒内开启。点击「停止共享」可随时结束。是否开启？",
            "确认剪贴板共享",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes ||
            !s.Valid(inventory)||host.Text.Trim()!=s.PeerIP||stream!=null&&stream.HasExited){s.Watch.Dispose();return;}
        share=s;
        shareButton.Text="停止共享";
        shareInfo.Text="等待对方开启剪贴板…";
        var clock=Stopwatch.StartNew();
        s.Watch.Tick+=delegate{
            if(share!=s)return;
            if(s.Stream!=null && s.Stream.HasExited)StopSharing();
            else if(clock.Elapsed.TotalSeconds>90)StopSharing("共享超时，请在两端重新开启");
        };
        s.Watch.Start();
        RunSharing(s,clock);
    }
    async Task<TcpClient> OpenPeer(Sharing s,bool initiate){
        var local=IPAddress.Parse(s.LocalIP);
        if(!initiate){
            s.Listener=new TcpListener(local,s.Port);
            s.Listener.ExclusiveAddressUse=true;
            s.Listener.Start(2);
            while(s.Active){
                var c=await s.Listener.AcceptTcpClientAsync();
                if(s.Active && ((IPEndPoint)c.Client.RemoteEndPoint).Address.ToString()==s.PeerIP){
                    s.Listener.Stop();s.Listener=null;return c;
                }
                c.Close();
            }
        }else{
            while(s.Active){
                var c=s.Socket=new TcpClient(new IPEndPoint(local,0));
                try{
                    var connect=c.ConnectAsync(IPAddress.Parse(s.PeerIP),s.Port);
                    if(await Task.WhenAny(connect,Task.Delay(2500))==connect){
                        await connect;
                        if(s.Active)return c;
                    }else{
                        c.Close();
                        try{await connect;}catch(ObjectDisposedException){}catch(SocketException){}
                    }
                }catch(SocketException){}
                c.Close();
                await Task.Delay(750);
            }
        }
        throw new OperationCanceledException();
    }
    async void RunSharing(Sharing s,Stopwatch clock){
        string end="共享已断开，请在两端重新开启";
        try{
            var c=await OpenPeer(s,s.Stream!=null);
            if(share!=s){c.Close();return;}
            s.Socket=c;c.NoDelay=true;
            c.ReceiveTimeout=c.SendTimeout=15000;
            var wire=c.GetStream();
            var r=new BinaryReader(wire);
            var w=new BinaryWriter(wire);
            await Task.Run(()=>{w.Write(Magic);if(r.ReadInt32()!=Magic)throw new InvalidDataException();});
            if(share!=s)return;
            if(!OnTunnel(s.LocalIP) || !s.Valid(inventory))return;
            clock.Stop();s.Ready=true;
            shareInfo.Text="共享中 · 现在可以复制";
            uint baseline=GetClipboardSequenceNumber();
            var board=new DesktopBoard(this,s);
            await Task.Run(()=>Exchange(r,w,board,baseline,s.Stream!=null));
        }catch(InvalidDataException){end="数据或版本不兼容，共享已停止";}
        catch(SocketException){end="连接失败，请检查组网和端口";}
        catch(Exception){ }
        finally{if(share==s)StopSharing(end);}
    }

    sealed class Clip {
        public byte Kind;
        public byte[] Bytes;
    }
    void ConfirmPaste(){
        var h=StreamWindow();
        if(share==null||!share.Ready||share.Stream!=streamProcess||h==IntPtr.Zero){
            MessageBox.Show(this,"请先在两端开启剪贴板共享，然后在远程窗口内选择输入位置。");return;
        }
        if(h!=GetForegroundWindow())return;
        share.Requested=GetClipboardSequenceNumber();
        share.Destination=h;
        share.PasteClock=Stopwatch.StartNew();
        shareInfo.Text="等待写入确认…";
    }
    interface Board {
        bool TakePaste(uint revision);
        void Paste(uint revision);
        uint Revision();
        Clip Read(uint expected);
        uint? Write(Clip item,uint expected);
        void Report(string message,bool success);
    }
    sealed class DesktopBoard:Board {
        readonly MyRemote app;
        readonly Sharing session;
        public DesktopBoard(MyRemote app,Sharing session){this.app=app;this.session=session;}
        T UI<T>(Func<T> action){
            return (T)app.Invoke(new Func<T>(delegate{
                if(app.share!=session || session.Stream!=null && session.Stream.HasExited)throw new OperationCanceledException();
                return action();
            }));
        }
        public bool TakePaste(uint revision){
            return UI(()=>{
                if(!session.Requested.HasValue)return false;
                bool ok=session.Requested==revision && session.PasteClock.ElapsedMilliseconds<5000;
                session.Requested=null;
                if(!ok)app.shareInfo.Text="复制内容已变化或操作超时，请重试";
                return ok;
            });
        }
        public void Paste(uint revision){
            UI(()=>{
                var h=app.StreamWindow();
                if(session.PasteClock.ElapsedMilliseconds<5000 && session.Requested==null &&
                   GetClipboardSequenceNumber()==revision && h!=IntPtr.Zero && h==session.Destination && GetForegroundWindow()==h){
                    SendKeys.SendWait("^v");app.shareInfo.Text="对端已确认，已发送粘贴快捷键";
                }else app.shareInfo.Text="焦点或内容变化，已取消粘贴";
                return true;
            });
        }
        public uint Revision(){return UI(()=>GetClipboardSequenceNumber());}
        public Clip Read(uint expected){
            return UI(()=>GetClipboardOwner()==app.Handle?null:ReadDesktop(expected));
        }
        public uint? Write(Clip item,uint expected){return UI(()=>WriteDesktop(app.Handle,item,expected));}
        public void Report(string message,bool success){
            UI(()=>{app.shareInfo.Text=message;if(success)System.Media.SystemSounds.Asterisk.Play();return true;});
        }
    }

    // One outstanding transaction. A reply is a receipt, a counter-offer or a conflict.
    const byte Idle=0, TextItem=1, PngItem=2, Written=3, Conflict=4, Busy=5;
    static void Send(BinaryWriter w,int seq,Clip clip,byte state){
        w.Write(seq);
        w.Write(clip==null?state:clip.Kind);
        if(clip!=null){w.Write(clip.Bytes.Length);w.Write(clip.Bytes);}
    }
    static Clip Receive(BinaryReader r,int seq,out byte state){
        if(r.ReadInt32()!=seq)throw new InvalidDataException();
        state=r.ReadByte();
        if(state>Busy)throw new InvalidDataException();
        if(state!=TextItem && state!=PngItem)return null;
        int size=r.ReadInt32();
        if(size<=0 || size>MaxBytes)throw new InvalidDataException();
        var bytes=r.ReadBytes(size);
        if(bytes.Length!=size)throw new EndOfStreamException();
        return new Clip{Kind=state,Bytes=bytes};
    }
    static byte Apply(Board b,Clip item,ref uint baseline){
        if(b.Revision()!=baseline)return Conflict;
        uint? after=b.Write(item,baseline);
        if(!after.HasValue)return b.Revision()!=baseline?Conflict:Busy;
        baseline=after.Value;
        return Written;
    }
    static void Exchange(BinaryReader r,BinaryWriter w,Board b,uint baseline,bool initiator,int rounds=int.MaxValue){
        for(int seq=1;seq<=rounds;seq++){
            byte state=Idle;
            Clip incoming=null;
            if(!initiator){
                incoming=Receive(r,seq,out state);
                if(incoming==null && state!=Idle)throw new InvalidDataException();
            }
            var rev=b.Revision();
            Clip outgoing=null;
            bool paste=initiator && b.TakePaste(rev);
            if(incoming==null && (rev!=baseline || paste)){
                try{
                    outgoing=b.Read(rev);
                    if(outgoing==null){baseline=rev;b.Report("未同步 · 格式或大小不支持",false);}
                    else b.Report("正在发送，请稍候…",false);
                }catch(ExternalException){b.Report("剪贴板忙，正在重试",false);}
            }
            if(initiator){
                Send(w,seq,outgoing,Idle);
                incoming=Receive(r,seq,out state);
                if(outgoing!=null && incoming!=null || incoming==null && (outgoing==null)!=(state==Idle))
                    throw new InvalidDataException();
            }else if(incoming==null){
                Send(w,seq,outgoing,Idle);
                if(outgoing!=null && (Receive(r,seq,out state)!=null || state<Written))throw new InvalidDataException();
            }
            if(incoming!=null){
                state=Apply(b,incoming,ref baseline);
                Send(w,seq,null,state);
            }
            if(state==Written){
                if(outgoing!=null)baseline=rev;
                b.Report(outgoing!=null?"已写入对方 · 可以粘贴":"已收到 · 可以粘贴",true);
                if(paste && outgoing!=null)b.Paste(rev);
            }else if(state==Conflict){
                baseline=rev;
                b.Report("两端同时复制，请重新复制",false);
            }else if(state==Busy)b.Report("写入忙，稍后重试",false);
            if(initiator && rounds==int.MaxValue)System.Threading.Thread.Sleep(180);
        }
    }

    [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern bool EmptyClipboard();
    [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format,IntPtr memory);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags,UIntPtr size);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr memory);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr memory);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr memory);

    static Clip ReadDesktop(uint expected){
        if(GetClipboardSequenceNumber()!=expected)throw new ExternalException();
        var d=Clipboard.GetDataObject();
        if(d==null)throw new ExternalException();
        if(d.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing",false) ||
           d.GetDataPresent("CanUploadToCloudClipboard",false) ||
           d.GetDataPresent("CanIncludeInClipboardHistory",false))return null;
        Clip result=null;
        if(d.GetDataPresent(DataFormats.Bitmap)){
            using(var image=d.GetData(DataFormats.Bitmap) as Image)
            using(var ms=new MemoryStream()){
                if(image==null || image.Width>16384 || image.Height>16384 || (long)image.Width*image.Height>MaxPixels)return null;
                image.Save(ms,ImageFormat.Png);
                if(ms.Length<=MaxBytes)result=new Clip{Kind=PngItem,Bytes=ms.ToArray()};
            }
        }else if(d.GetDataPresent(DataFormats.UnicodeText)){
            var text=d.GetData(DataFormats.UnicodeText) as string;
            if(!String.IsNullOrEmpty(text) && text.Length<=MaxBytes && Utf.GetByteCount(text)<=MaxBytes)
                result=new Clip{Kind=TextItem,Bytes=Utf.GetBytes(text)};
        }
        if(GetClipboardSequenceNumber()!=expected)throw new ExternalException();
        return result;
    }
    static byte[] Decode(Clip item){
        var data=item.Bytes;
        if(item.Kind==TextItem){
            var text=Utf.GetString(data);
            if(text.IndexOf('\0')>=0)throw new InvalidDataException();
            return Encoding.Unicode.GetBytes(text+"\0");
        }
        if(data.Length<33 || !data.Take(8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}) ||
           Encoding.ASCII.GetString(data,12,4)!="IHDR")throw new InvalidDataException();
        int width=IPAddress.NetworkToHostOrder(BitConverter.ToInt32(data,16));
        int height=IPAddress.NetworkToHostOrder(BitConverter.ToInt32(data,20));
        if(width<=0 || height<=0 || width>16384 || height>16384 || (long)width*height>MaxPixels)throw new InvalidDataException();
        using(var src=new MemoryStream(data))
        using(var img=Image.FromStream(src,false,true))
        using(var bmp=new Bitmap(width,height,PixelFormat.Format24bppRgb))
        using(var ms=new MemoryStream()){
            using(var g=Graphics.FromImage(bmp)){g.Clear(Color.White);g.DrawImageUnscaled(img,0,0);}
            bmp.Save(ms,ImageFormat.Bmp);
            return ms.ToArray().Skip(14).ToArray();
        }
    }
    static IntPtr Allocate(byte[] bytes){
        IntPtr mem=GlobalAlloc(2,(UIntPtr)(uint)bytes.Length);
        if(mem==IntPtr.Zero)throw new OutOfMemoryException();
        var p=GlobalLock(mem);
        if(p==IntPtr.Zero){GlobalFree(mem);throw new OutOfMemoryException();}
        Marshal.Copy(bytes,0,p,bytes.Length);GlobalUnlock(mem);return mem;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint RegisterClipboardFormat(string name);
    static uint? WriteDesktop(IntPtr hwnd,Clip item,uint expected){
        var converted=Decode(item);
        var mem=Allocate(converted);
        IntPtr png=IntPtr.Zero;
        try{
            uint fmt=0;
            if(item.Kind==PngItem){fmt=RegisterClipboardFormat("PNG");png=Allocate(item.Bytes);}
            if(!OpenClipboard(hwnd))return null;
            try{
                if(GetClipboardSequenceNumber()!=expected || !EmptyClipboard())return null;
                if(SetClipboardData(item.Kind==TextItem?13u:8u,mem)==IntPtr.Zero)throw new IOException();
                mem=IntPtr.Zero;
                if(fmt!=0 && SetClipboardData(fmt,png)!=IntPtr.Zero)png=IntPtr.Zero;
                return GetClipboardSequenceNumber();
            }finally{CloseClipboard();}
        }finally{if(mem!=IntPtr.Zero)GlobalFree(mem);if(png!=IntPtr.Zero)GlobalFree(png);}
    }

    // Isolated loopback tests. No access to the interactive Windows clipboard.
    sealed class FakeBoard:Board {
        public uint Rev=1;
        public int Writes,Acks;
        public Clip Item;
        public bool BusyOnce,Request;
        public int Pastes;
        public bool TakePaste(uint rev){bool value=Request;Request=false;return value;}
        public void Paste(uint rev){if(Acks==0)throw new InvalidOperationException();Pastes++;}
        public uint Revision(){return Rev;}
        public Clip Read(uint expected){return Item;}
        public uint? Write(Clip item,uint expected){
            if(BusyOnce){BusyOnce=false;return null;}
            if(Rev!=expected)return null;
            Decode(item);Item=item;Writes++;return ++Rev;
        }
        public void Report(string message,bool success){if(success)Acks++;}
    }
    static void VerifyPair(FakeBoard a,FakeBoard b,uint av,uint bv){
        var l=new TcpListener(IPAddress.Loopback,0);
        l.Start();
        try{
            using(var x=new TcpClient("127.0.0.1",((IPEndPoint)l.LocalEndpoint).Port))
            using(var y=l.AcceptTcpClient()){
                x.SendTimeout=x.ReceiveTimeout=y.SendTimeout=y.ReceiveTimeout=4000;
                x.NoDelay=y.NoDelay=true;
                var server=Task.Run(()=>Exchange(new BinaryReader(y.GetStream()),new BinaryWriter(y.GetStream()),b,bv,false,3));
                Exchange(new BinaryReader(x.GetStream()),new BinaryWriter(x.GetStream()),a,av,true,3);
                server.GetAwaiter().GetResult();
            }
        }finally{l.Stop();}
    }
    static bool ClipboardTests(){
        try{return DoClipboardTests();}catch(Exception ex){Console.Error.WriteLine(ex.GetType().Name+" "+ex.Message);return false;}
    }
    static bool DoClipboardTests(){
        var first=new FakeBoard{Request=true,Item=new Clip{Kind=TextItem,Bytes=Utf.GetBytes("paste")}};
        var second=new FakeBoard();
        VerifyPair(first,second,1,1);
        if(first.Pastes!=1||second.Writes!=1)return false;
        first.Request=true;second.Rev++;
        VerifyPair(first,second,1,1);
        if(first.Pastes!=1)return false;
        var a=new FakeBoard();
        var b=new FakeBoard();
        var text=new Clip{Kind=TextItem,Bytes=Utf.GetBytes("遥映\r\n🍀")};
        a.Item=text;
        VerifyPair(a,b,1,1);
        if(b.Item!=null || b.Writes!=0)return false;
        a.Rev++;b.BusyOnce=true;
        VerifyPair(a,b,1,1);
        if(a.Acks!=1 || b.Writes!=1 || a.Writes!=0 || !b.Item.Bytes.SequenceEqual(text.Bytes))return false;
        using(var image=new Bitmap(64,64))
        using(var data=new MemoryStream()){
            image.SetPixel(2,2,Color.Blue);image.Save(data,ImageFormat.Png);
            b.Item=new Clip{Kind=PngItem,Bytes=data.ToArray()};
        }
        b.Rev++;VerifyPair(a,b,2,2);
        if(a.Writes!=1 || b.Writes!=1 || a.Item.Kind!=PngItem || !a.Item.Bytes.SequenceEqual(b.Item.Bytes))return false;
        a.Rev++;b.Rev++;VerifyPair(a,b,3,3);
        if(a.Writes!=1 || b.Writes!=1)return false;
        a.Rev++; VerifyPair(a,b,4,4);
        if(b.Writes!=2 || b.Item.Kind!=PngItem)return false;
        b.Item=text;b.Rev++;VerifyPair(a,b,5,5);
        if(a.Writes!=2 || !a.Item.Bytes.SequenceEqual(text.Bytes))return false;
        b.Rev++; VerifyPair(a,b,6,6);
        if(a.Writes!=3 || b.Writes!=2)return false;
        uint old=2;
        if(Apply(a,text,ref old)!=Conflict || a.Writes!=3)return false;
        using(var buf=new MemoryStream()){
            var w=new BinaryWriter(buf);w.Write(1);w.Write(PngItem);w.Write(MaxBytes+1);
            buf.Position=0;byte state;
            try{Receive(new BinaryReader(buf),1,out state);return false;}catch(InvalidDataException){}
        }
        var session=new Sharing{LocalIP="100.64.0.1",LocalID="me",PeerID="p",PeerIP="100.64.0.2"};
        var net=Parse(@"{""BackendState"":""Running"",""Self"":{""ID"":""me"",""TailscaleIPs"":[""100.64.0.1""]},""Peer"":{""p"":{""ID"":""p"",""Online"":true,""TailscaleIPs"":[""100.64.0.2""]}}}");
        if(!session.Valid(net))return false;
        net.Peer["p"].ID="other";
        if(session.Valid(net))return false;
        return TailIP("100.64.1.5") && !TailIP("192.168.1.1");
    }
}
