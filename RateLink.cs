using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Diagnostics;

partial class MyRemote {
    const int HintMagic=0x59524832, LiveMagic=0x59524C32;
    sealed class RateMailbox:IDisposable {
        readonly MemoryMappedFile map;
        readonly MemoryMappedViewAccessor data;
        public RateMailbox(string ip){
            map=MemoryMappedFile.CreateNew(@"Local\YaoyingRateV2-"+ip,32);
            data=map.CreateViewAccessor();
        }
        public void Dispose(){data.Dispose();map.Dispose();}
        public void Hint(int kbps){
            data.Write(16,0);
            data.Write(0,kbps);
            data.Write(4,Environment.TickCount);
        }
        public int[] Live(){
            int stamp=data.ReadInt32(16);
            int rate=data.ReadInt32(8),top=data.ReadInt32(12);
            if(stamp==0||unchecked((uint)(Environment.TickCount-stamp))>5500||
                !ValidLive(rate,top)||stamp!=data.ReadInt32(16))return new int[2];
            return new[]{rate,top};
        }
        public int Respond(TcpClient c,Stopwatch throttle){
            c.NoDelay=true;c.SendTimeout=1800;c.ReceiveTimeout=1200;
            var io=c.GetStream();
            var read=new BinaryReader(io);var write=new BinaryWriter(io);
            int magic=read.ReadInt32();
            if(magic==QuickMagic){
                if(!throttle.IsRunning||throttle.ElapsedMilliseconds>=4000){
                    throttle.Restart();SendSample(write);
                }
            }else if(magic==HintMagic){
                int kbps=read.ReadInt32();
                if(kbps<1000||kbps>500000)return 0;
                Hint(kbps);write.Write(HintMagic);write.Write(kbps);
                return kbps;
            }else if(magic==LiveMagic){
                int[] pair=Live();
                write.Write(LiveMagic);write.Write(pair[0]);write.Write(pair[1]);
            }
            return 0;
        }
    }
    static bool ValidLive(int rate,int top){return rate>0&&rate<=top&&top<=500000;}
    static int[] ExchangeRate(TcpClient c,int hint){
        c.NoDelay=true;c.ReceiveTimeout=c.SendTimeout=1200;
        var io=c.GetStream();
        var read=new BinaryReader(io);var write=new BinaryWriter(io);
        int magic=hint>0?HintMagic:LiveMagic;
        write.Write(magic);
        if(hint>0)write.Write(hint);
        if(read.ReadInt32()!=magic)return null;
        int rate=read.ReadInt32();
        if(hint>0)return rate==hint?new[]{hint}:null;
        int top=read.ReadInt32();
        return ValidLive(rate,top)?new[]{rate,top}:null;
    }
    static async Task<int[]> RateRequest(Sharing r,int hint){
        if(r==null)return null;
        try{
            using(var c=new TcpClient(new IPEndPoint(IPAddress.Parse(r.LocalIP),0))){
                var open=c.ConnectAsync(IPAddress.Parse(r.PeerIP),QuickPort);
                if(await Task.WhenAny(open,Task.Delay(950))!=open){
                    c.Close();try{await open;}catch(Exception){}return null;
                }
                await open;
                return await Task.Run(()=>ExchangeRate(c,hint));
            }
        }catch(Exception){return null;}
    }
    int targetK,ceilingK;
    long nextRatePoll,lastRate;
    bool rateBusy;
    async void PollTarget(int ticket){
        if(rateBusy||closingStream||!IsVideo(StreamWindow()))return;
        rateBusy=true;
        try{
            var peer=QuickPeer();
            if(peer==null||peer.PeerID!=lastID||peer.PeerIP!=streamAddress)return;
            var msg=await RateRequest(peer,0);
            if(IsDisposed||ticket!=streamAttempt||!Running||!peer.Valid(inventory)||host.Text.Trim()!=streamAddress||
                msg==null||msg[1]>currentRate*1000)return;
            targetK=msg[0];ceilingK=msg[1];lastRate=elapsed.ElapsedMilliseconds;
            rateSummary.Text=String.Format("目标 {0:0.0} M  ·  视频上限 {1:0.0} M",targetK/1000d,ceilingK/1000d);
        }catch(Exception){}finally{rateBusy=false;}
    }
    static string RateLabel(int live,int cap){
        return live>0?String.Format("目标 {0:0.0} / 上限 {1}M",live/1000d,cap):"目标 — / 上限 "+cap+"M";
    }
    static bool RateLinkTests(){
        if(ValidLive(26000,25000)||ValidLive(0,2000)||ValidLive(1,999999)||
           !RateLabel(0,25).Contains("—")||!RateLabel(12500,25).Contains("25M"))return false;
        string id="test-"+Guid.NewGuid().ToString("N");
        using(var bridge=new RateMailbox(id))
        using(var other=MemoryMappedFile.OpenExisting(@"Local\YaoyingRateV2-"+id))
        using(var view=other.CreateViewAccessor()){
            var listener=new TcpListener(IPAddress.Loopback,0);
            try{
                listener.Start();
                var throttle=new Stopwatch();
                Func<int,int[]> request=hint=>{
                    var task=Task.Run(()=>{using(var c=listener.AcceptTcpClient())bridge.Respond(c,throttle);});
                    using(var c=new TcpClient()){
                        c.Connect((IPEndPoint)listener.LocalEndpoint);
                        var response=ExchangeRate(c,hint);
                        if(!task.Wait(2500))throw new TimeoutException();
                        return response;
                    }
                };
                var sampleTask=Task.Run(()=>{using(var c=listener.AcceptTcpClient())bridge.Respond(c,throttle);});
                using(var c=new TcpClient()){
                    c.Connect((IPEndPoint)listener.LocalEndpoint);
                    if(ReadSample(c)<=0||!sampleTask.Wait(3000))return false;
                }
                if(request(8000)==null||view.ReadInt32(0)!=8000||request(0)!=null)return false;
                view.Write(8,14100);view.Write(12,18458);view.Write(16,Environment.TickCount);
                var live=request(0);
                if(live==null||live[0]!=14100||live[1]!=18458)return false;
                view.Write(16,unchecked(Environment.TickCount-6000));
                return request(0)==null;
            }finally{listener.Stop();}
        }
    }
}
