using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MyRemote {
    const int ClipboardPort=47999, MaxClipboardBytes=16*1024*1024;
    TcpListener clipboardListener;
    readonly object clipboardGate=new object();
    readonly List<NetworkStream> clipboardPeers=new List<NetworkStream>();
    Timer clipboardPoll;
    string clipboardHash="";
    bool applyingRemoteClipboard;
    bool clipboardConnecting;
    byte stableKind;
    byte[] stableData;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr GetClipboardOwner();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hWnd,out uint processId);

    void ClipboardBridgeStart(){
        try{
            clipboardListener=new TcpListener(IPAddress.Any,ClipboardPort);clipboardListener.Start();
            Task.Run(async delegate{await ClipboardAcceptLoop();});
            clipboardPoll=new Timer{Interval=500};clipboardPoll.Tick+=delegate{ClipboardPoll();};clipboardPoll.Start();
        }catch(SocketException){
            clipboardListener=null;
        }
        FormClosed+=delegate{if(clipboardPoll!=null)clipboardPoll.Stop();try{if(clipboardListener!=null)clipboardListener.Stop();}catch{} };
    }
    async Task ClipboardAcceptLoop(){
        while(clipboardListener!=null){
            try{var client=await clipboardListener.AcceptTcpClientAsync();AddClipboardPeer(client);}
            catch(ObjectDisposedException){return;}catch(SocketException){return;}
        }
    }
    void ClipboardBridgeConnect(string address){
        if(!LocalAddress(address)||clipboardConnecting)return;
        clipboardConnecting=true;
        Task.Run(async delegate{
            try{
                for(int i=0;i<30;i++){
                    try{var client=new TcpClient();var connect=client.ConnectAsync(address,ClipboardPort);if(await Task.WhenAny(connect,Task.Delay(1200))==connect&&client.Connected){AddClipboardPeer(client);return;}client.Close();}
                    catch(Exception){}
                    await Task.Delay(800);
                }
            }finally{clipboardConnecting=false;}
        });
    }
    void AddClipboardPeer(TcpClient client){
        client.NoDelay=true;var stream=client.GetStream();
        lock(clipboardGate)clipboardPeers.Add(stream);
        Task.Run(()=>ClipboardReadLoop(stream));
    }
    async Task ClipboardReadLoop(NetworkStream stream){
        try{
            while(true){
                byte[] header=await ReadExact(stream,4);if(header==null)return;
                int size=BitConverter.ToInt32(header,0);if(size<1||size>MaxClipboardBytes)return;
                byte[] packet=await ReadExact(stream,size);if(packet==null)return;
                byte kind=packet[0];var data=new byte[size-1];Buffer.BlockCopy(packet,1,data,0,data.Length);
                if(kind==1||kind==2)BeginInvoke(new Action(()=>ApplyRemoteClipboard(kind,data)));
            }
        }catch(Exception){}
        finally{lock(clipboardGate)clipboardPeers.Remove(stream);try{stream.Dispose();}catch{} }
    }
    static async Task<byte[]> ReadExact(NetworkStream stream,int count){
        var data=new byte[count];int offset=0;
        while(offset<count){int n=await stream.ReadAsync(data,offset,count-offset);if(n<=0)return null;offset+=n;}
        return data;
    }
    void ClipboardPoll(){
        if(applyingRemoteClipboard||!CanReadClipboard())return;
        try{
            if(IsMoonlightClipboardOwner()){
                if(stableData!=null)ApplyRemoteClipboard(stableKind,stableData);
                return;
            }
            byte kind;byte[] data;GetClipboardPacket(out kind,out data);if(data==null)return;
            string hash=Hash(kind,data);if(hash==clipboardHash)return;clipboardHash=hash;stableKind=kind;stableData=data;BroadcastClipboard(kind,data);
        }catch(Exception){}
    }
    bool IsMoonlightClipboardOwner(){
        try{
            uint pid;var hwnd=GetClipboardOwner();if(hwnd==IntPtr.Zero||GetWindowThreadProcessId(hwnd,out pid)==0)return false;
            using(var p=Process.GetProcessById((int)pid))return p.ProcessName.IndexOf("Moonlight",StringComparison.OrdinalIgnoreCase)>=0;
        }catch{return false;}
    }
    bool CanReadClipboard(){try{return Clipboard.ContainsText()||Clipboard.ContainsImage();}catch{return false;}}
    void GetClipboardPacket(out byte kind,out byte[] data){
        kind=0;data=null;
        if(Clipboard.ContainsImage()){
            using(var image=Clipboard.GetImage())using(var ms=new MemoryStream()){image.Save(ms,ImageFormat.Png);data=ms.ToArray();kind=2;}
        }else if(Clipboard.ContainsText()){
            data=Encoding.UTF8.GetBytes(Clipboard.GetText(TextDataFormat.UnicodeText));kind=1;
        }
    }
    void ApplyRemoteClipboard(byte kind,byte[] data){
        try{
            applyingRemoteClipboard=true;clipboardHash=Hash(kind,data);
            stableKind=kind;stableData=data;
            if(kind==1)Clipboard.SetText(Encoding.UTF8.GetString(data),TextDataFormat.UnicodeText);
            else using(var ms=new MemoryStream(data))using(var image=Image.FromStream(ms))Clipboard.SetImage(new Bitmap(image));
        }catch(Exception){}finally{applyingRemoteClipboard=false;}
    }
    static string Hash(byte kind,byte[] data){
        using(var sha=SHA256.Create()){var all=new byte[data.Length+1];all[0]=kind;Buffer.BlockCopy(data,0,all,1,data.Length);return Convert.ToBase64String(sha.ComputeHash(all));}
    }
    void BroadcastClipboard(byte kind,byte[] data){
        byte[] packet=new byte[data.Length+5];Buffer.BlockCopy(BitConverter.GetBytes(data.Length+1),0,packet,0,4);packet[4]=kind;Buffer.BlockCopy(data,0,packet,5,data.Length);
        NetworkStream[] peers;lock(clipboardGate)peers=clipboardPeers.ToArray();
        foreach(var peer in peers)Task.Run(async()=>{try{await peer.WriteAsync(packet,0,packet.Length);}catch{lock(clipboardGate)clipboardPeers.Remove(peer);}});
    }
}
