using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MyRemote {
    Sharing probe;
    const int ProbePort=48177, ProbeMagic=0x59535031;
    Button speedButton;
    void CancelProbe(){
        var s=probe;if(s==null)return;probe=null;s.Active=false;
        s.Watch.Dispose();
        if(s.Listener!=null)s.Listener.Stop();
        if(s.Socket!=null)s.Socket.Close();
        speedButton.Text="网络测速";status.Text="测速已停止。";
    }
    sealed class Sample{
        public double Down,Up,Rtt,Jitter;
        public int Missed;
    }
    static int Advice(Sample m,int presetRes,int frames,int codec){
        int ceiling=(int)Math.Round(new[]{9,17,30,60}[presetRes]*Math.Sqrt(frames/60d)*(codec==1?1.3:codec==3?.84:1));
        return Math.Max(0,Math.Min(ceiling,(int)Math.Floor(m.Down*(m.Jitter>12?.50:.68)-.5)));
    }
    static double Transfer(BinaryReader r,BinaryWriter w,bool send,byte[] block){
        var watch=Stopwatch.StartNew();
        for(int i=0;i<32;i++){
            if(send)w.Write(block);
            else{
                int offset=0;
                while(offset<block.Length){
                    int read=r.Read(block,offset,block.Length-offset);
                    if(read==0)throw new EndOfStreamException();
                    offset+=read;
                }
            }
        }
        if(send){if(r.ReadByte()!=42)throw new InvalidDataException();}
        else w.Write((byte)42);
        return 32d*block.Length*8/Math.Max(0.000001,watch.Elapsed.TotalSeconds)/1000000;
    }
    static Sample ProbeWire(TcpClient client,bool control){
        client.NoDelay=true;client.SendTimeout=client.ReceiveTimeout=15000;
        var wire=client.GetStream();var r=new BinaryReader(wire);var w=new BinaryWriter(wire);
        w.Write(ProbeMagic);w.Write(control);
        if(r.ReadInt32()!=ProbeMagic||r.ReadBoolean()==control)throw new InvalidDataException();
        var times=new double[9];
        var data=new byte[65536];new Random().NextBytes(data);
        for(int i=0;i<times.Length;i++){
            var watch=Stopwatch.StartNew();
            if(control)w.Write(i);
            if(r.ReadInt32()!=i)throw new InvalidDataException();
            if(!control)w.Write(i);
            times[i]=watch.Elapsed.TotalMilliseconds;
        }
        var down=new double[3];var up=new double[3];
        for(int i=0;i<3;i++){
            down[i]=Transfer(r,w,!control,data);
            up[i]=Transfer(r,w,control,data);
        }
        if(control){
            Array.Sort(down);Array.Sort(up);
            w.Write(down[1]);w.Write(up[1]);w.Write(times.Skip(1).Average());
            w.Write(Enumerable.Range(2,7).Average(i=>Math.Abs(times[i]-times[i-1])));
            if(r.ReadByte()!=43)throw new InvalidDataException();
            return new Sample{Down=down[1],Up=up[1],Rtt=times.Skip(1).Average(),Jitter=Enumerable.Range(2,7).Average(i=>Math.Abs(times[i]-times[i-1]))};
        }
        var result=new Sample{Down=r.ReadDouble(),Up=r.ReadDouble(),Rtt=r.ReadDouble(),Jitter=r.ReadDouble()};
        w.Write((byte)43);return result;
    }
    async void MeasureNetwork(){
        if(probe!=null){CancelProbe();return;}
        var p=devices.SelectedItem as Peer;
        var self=inventory==null?null:inventory.Self;
        if(p==null||!p.Online||self==null||!TailIP(self.IP)||!TailIP(p.IP)||String.IsNullOrEmpty(p.ID)||!OnTunnel(self.IP)){
            MessageBox.Show(this,"请在两端选择在线的 Tailscale 设备。仅测本机公网请用「更多 → 公网测速」。");return;
        }
        var choice=MessageBox.Show(this,"与 "+p.Name+"（"+p.IP+"）双向测速，约 12 MiB，可能短暂影响串流。\n\n是  ·  本机为控制端，发起测速\n否  ·  本机为被控端，等待对方测速\n取消  ·  不测速\n\n两端选中对方后分别选择对应角色，90 秒内有效。","两端测速",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button3);
        if(choice==DialogResult.Cancel||probe!=null)return;
        bool control=choice==DialogResult.Yes;
        var s=new Sharing{LocalIP=self.IP,LocalID=self.ID,PeerIP=p.IP,PeerID=p.ID,Port=ProbePort,Watch=new Timer{Interval=90000}};
        if(!s.Valid(inventory)||host.Text.Trim()!=p.IP){s.Watch.Dispose();return;}
        probe=s;speedButton.Text="取消测速";status.Text="等待 "+p.Name+" · 对方请选择"+(control?"被控端（否）":"控制端（是）");
        s.Watch.Tick+=delegate{if(probe==s){CancelProbe();status.Text="测速超时，请检查双方角色和网络策略。";}};s.Watch.Start();
        Sample result=null;
        try{
            var c=await OpenPeer(s,control);
            if(probe!=s){c.Close();return;}
            s.Socket=c;status.Text="正在测量往返时延、抖动和双向吞吐量…";
            result=await Task.Run(()=>ProbeWire(c,control));
        }catch(Exception){ }
        if(probe!=s||IsDisposed)return;
        CancelProbe();
        if(result==null){status.Text="测速未完成，请检查设备、版本与 TCP 48177 的网络策略。";return;}
        if(control){recent=result;recentPeer=p.ID;freshness.Restart();}
        string metrics=String.Format("被控端 → 控制端   {0:F1} Mbps\n控制端 → 被控端   {1:F1} Mbps\n往返延迟   {2:F1} ms       抖动   {3:F1} ms",result.Down,result.Up,result.Rtt,result.Jitter);
        status.Text=String.Format("串流方向 {0:F1} Mbps   ·   往返 {1:F1} ms   ·   抖动 {2:F1} ms",result.Down,result.Rtt,result.Jitter);
        int rate=Advice(result,resolution.SelectedIndex,(int)fps.Value,codec.SelectedIndex);
        if(!control||rate==0){MessageBox.Show(this,metrics+(rate==0?"\n可用带宽过低，建议稍后重试。":""),"两端测速");return;}
        if(MessageBox.Show(this,metrics+"\n\nTCP 参考值，丢帧请看串流统计。\n当前画质建议 "+rate+" Mbps"+(rate<8?"，建议同时降低分辨率或帧率":"")+"。\n应用到码率输入框？","应用推荐配置",MessageBoxButtons.YesNo)==DialogResult.Yes && host.Text.Trim()==p.IP){
            mbps.Value=rate;if(Running)Reconfigure();
        }
    }
}
