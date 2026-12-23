using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MyRemote {
    // Unicode DEVMODEW display layout, no driver-private data.
    [StructLayout(LayoutKind.Explicit,Size=220)]
    struct DisplayMode {
        [FieldOffset(68)]public ushort Size;
        [FieldOffset(70)]public ushort Extra;
        [FieldOffset(72)]public uint Fields;
        [FieldOffset(76)]public int X;
        [FieldOffset(80)]public int Y;
        [FieldOffset(84)]public int Orientation;
        [FieldOffset(168)]public int Bpp;
        [FieldOffset(172)]public int W;
        [FieldOffset(176)]public int H;
        [FieldOffset(180)]public int Flags;
        [FieldOffset(184)]public int Hz;
        public override string ToString(){return W+" × "+H+"   /   "+Hz+" Hz";}
        public bool Same(DisplayMode other){return W==other.W && H==other.H && Hz==other.Hz && Orientation==other.Orientation && Bpp==other.Bpp;}
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool EnumDisplaySettings(string device,int index,ref DisplayMode mode);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern int ChangeDisplaySettingsEx(string device,ref DisplayMode mode,IntPtr hwnd,uint flags,IntPtr param);
    static DisplayMode CurrentMode(string device){
        var m=new DisplayMode{Size=220};
        if(!EnumDisplaySettings(device,-1,ref m))throw new InvalidOperationException("显示器状态变化，请重新打开面板。");
        return m;
    }
    static IEnumerable<DisplayMode> AvailableModes(string device,DisplayMode current){
        var seen=new HashSet<string>();
        for(int i=0;i<8192;i++){
            var m=new DisplayMode{Size=220};
            if(!EnumDisplaySettings(device,i,ref m))break;
            if(m.Bpp==current.Bpp&&m.Orientation==current.Orientation&&m.W>=640&&m.H>=480&&m.Hz>=24&&(m.Flags&2)==0 && seen.Add(m.ToString()))yield return m;
        }
    }
    static int SwitchMode(string device,DisplayMode m,bool testOnly){
        m.Fields=0x80000|0x100000|0x400000;
        m.Extra=0;
        return ChangeDisplaySettingsEx(device,ref m,IntPtr.Zero,testOnly?2u:0u,IntPtr.Zero);
    }
    static string AdapterList(){
        var names=new List<string>();
        try{
            using(var q=new ManagementObjectSearcher("SELECT Name,ConfigManagerErrorCode FROM Win32_VideoController"))
            using(var items=q.Get()){
                foreach(ManagementObject item in items)using(item){
                    names.Add((Convert.ToInt32(item["ConfigManagerErrorCode"])==0?"正常   ":"请检查   ")+item["Name"]);
                }
            }
        }catch(Exception){return "未能读取驱动清单，可在 Windows 设备管理器中查看。";}
        return String.Join(Environment.NewLine,names);
    }
    static void TryDisplay(Form parent,string device,DisplayMode original,DisplayMode selected){
        if(!CurrentMode(device).Same(original))throw new InvalidOperationException("当前模式已改变，请刷新。");
        if(original.Same(selected))return;
        if(SwitchMode(device,selected,true)!=0)throw new InvalidOperationException("驱动不接受此模式。");
        if(MessageBox.Show(parent,"即将临时调整本机 "+device+" 至 "+selected+"。\n画面可能闪烁或中断。未在 15 秒内确认将尝试恢复。","试用显示模式",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        if(!CurrentMode(device).Same(original))throw new InvalidOperationException("屏幕已更改，请刷新后再试。");
        bool keep=false;
        if(SwitchMode(device,selected,false)!=0)throw new InvalidOperationException("未能切换显示模式。");
        try{
            if(!CurrentMode(device).Same(selected))throw new InvalidOperationException("驱动未应用所选模式。");
            using(var f=new Form{Text="确认显示模式",StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(390,130),TopMost=true,Font=parent.Font,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false})
            using(var t=new Timer{Interval=250}){
                var label=new Label{Text="正在检查新画面…",TextAlign=ContentAlignment.MiddleCenter};
                var ok=new Button{Text="保留本次模式",DialogResult=DialogResult.OK};
                var no=new Button{Text="立即恢复",DialogResult=DialogResult.Cancel};
                label.SetBounds(8,8,374,50);ok.SetBounds(30,68,155,42);no.SetBounds(205,68,155,42);
                f.Controls.AddRange(new Control[]{label,no,ok});f.CancelButton=no;
                var clock=System.Diagnostics.Stopwatch.StartNew();
                t.Tick+=delegate{
                    int seconds=15-(int)clock.Elapsed.TotalSeconds;
                    if(seconds<=0){t.Stop();f.Close();}else label.Text=selected+"\n"+seconds+" 秒后恢复之前的模式";
                };
                t.Start();keep=f.ShowDialog(parent)==DialogResult.OK && clock.Elapsed.TotalSeconds<15;
            }
        }finally{
            if(!keep && (SwitchMode(device,original,false)!=0 || !CurrentMode(device).Same(original)))
                MessageBox.Show(parent,"无法恢复，请检查 Windows 显示设置。");
        }
    }
    static int CheckScreens(){
        int count=0;
        foreach(var screen in Screen.AllScreens){
            var current=CurrentMode(screen.DeviceName);
            var modes=AvailableModes(screen.DeviceName,current).ToArray();
            Console.WriteLine("{0} x {1}, {2} Hz, {3} supported modes, current listed = {4}",
                current.W,current.H,current.Hz,modes.Length,modes.Any(m=>m.Same(current)));
            if(current.W<=0||current.H<=0||modes.Length==0)return 16;
            count++;
        }
        return count==0?17:0;
    }
    void ScreenPanel(){
        using(var f=new Form{Text="遥映 · 本机屏幕与虚拟显示器",ClientSize=new Size(548,424),Font=Font,BackColor=paper,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
            var which=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
            var modes=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
            var caption=new Label{Text="当前输出中的屏幕  ·  包含已激活的虚拟屏",ForeColor=dim};
            var adapters=new TextBox{Multiline=true,ReadOnly=true,BorderStyle=BorderStyle.None,BackColor=field,ScrollBars=ScrollBars.Vertical,Text="正在读取…"};
            var hint=new Label{Text="本机适配器  ·  驱动已安装不代表有活动屏幕",ForeColor=dim};
            var tryBtn=new Button{Text="试用 15 秒"};
            var refresh=new Button{Text="刷新"};
            var windows=new Button{Text="Windows 显示设置"};
            var capture=new Button{Text="Sunshine 采集设置"};
            var note=new Label{Text="仅调整本机已有的活动屏幕。要调整远端，请在被控端的遥映打开本面板。不会安装、卸载或强制启用驱动。",ForeColor=dim};
            caption.SetBounds(22,16,500,26);which.SetBounds(22,46,390,32);refresh.SetBounds(423,42,101,34);
            modes.SetBounds(22,90,390,32);tryBtn.SetBounds(423,86,101,34);
            hint.SetBounds(22,140,501,26);adapters.SetBounds(22,172,502,132);
            note.SetBounds(22,316,504,50);windows.SetBounds(22,369,244,38);capture.SetBounds(280,369,244,38);
            f.Controls.AddRange(new Control[]{which,modes,caption,adapters,hint,tryBtn,refresh,windows,capture,note});
            Screen[] screens=new Screen[0];DisplayMode before=new DisplayMode();
            which.SelectedIndexChanged+=delegate{
                tryBtn.Enabled=false;modes.Items.Clear();
                if(which.SelectedIndex<0)return;
                try{
                    var device=screens[which.SelectedIndex].DeviceName;
                    before=CurrentMode(device);
                    foreach(var m in AvailableModes(device,before).OrderByDescending(x=>x.W).ThenByDescending(x=>x.Hz)){
                        int i=modes.Items.Add(m);if(m.Same(before))modes.SelectedIndex=i;
                    }
                    tryBtn.Enabled=modes.Items.Count>0;
                }catch(Exception ex){MessageBox.Show(f,ex.Message);}
            };
            Action reload=async delegate{
                string previous=which.SelectedIndex<0?"":screens[which.SelectedIndex].DeviceName;
                which.Items.Clear();screens=Screen.AllScreens;
                foreach(var s in screens)which.Items.Add(s.DeviceName+(s.Primary?"  主屏":"")+"  ·  "+s.Bounds.Width+" × "+s.Bounds.Height);
                if(screens.Length>0)which.SelectedIndex=Math.Max(0,Array.FindIndex(screens,s=>s.DeviceName==previous));
                refresh.Enabled=false;var result=await Task.Run(()=>AdapterList());
                if(!f.IsDisposed){adapters.Text=result;refresh.Enabled=true;}
            };
            refresh.Click+=delegate{reload();};
            f.Shown+=delegate{reload();};
            windows.Click+=delegate{System.Diagnostics.Process.Start("ms-settings:display");};
            capture.Click+=delegate{System.Diagnostics.Process.Start("https://localhost:47990/config");};
            tryBtn.Click+=delegate{
                if(which.SelectedIndex<0||modes.SelectedIndex<0)return;
                try{TryDisplay(f,screens[which.SelectedIndex].DeviceName,before,(DisplayMode)modes.SelectedItem);}
                catch(Exception ex){MessageBox.Show(f,ex.Message);}
                reload();
            };
            f.ShowDialog(this);
        }
    }
}
