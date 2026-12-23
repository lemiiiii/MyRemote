using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MyRemote {
    // Register only this explicit shortcut. No raw keyboard listener or input log.
    const int PasteHotkey=0x4256;
    [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr window,int id);
    delegate void ForegroundChange(IntPtr hook,uint eventId,IntPtr hwnd,int obj,int child,uint tid,uint time);
    [DllImport("user32.dll")]static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,ForegroundChange handler,uint process,uint thread,uint flags);
    [DllImport("user32.dll")]static extern bool UnhookWinEvent(IntPtr hook);
    ForegroundChange focusCallback;
    IntPtr focusWatch,registered;
    bool pasteEnabled,hotkeyError,replaying;
    int focusGeneration;
    static bool CanPaste(bool enabled,bool ready,bool current,bool foreground,bool video,bool sending){
        return enabled && ready && current && foreground && video && !sending;
    }
    void DropHotkey(){
        if(registered==IntPtr.Zero)return;
        UnregisterHotKey(registered,PasteHotkey);
        registered=IntPtr.Zero;
    }
    void DisablePaste(){
        pasteEnabled=false;hotkeyError=false;focusGeneration++;
        DropHotkey();
        if(focusWatch!=IntPtr.Zero){UnhookWinEvent(focusWatch);focusWatch=IntPtr.Zero;}
        focusCallback=null;
    }
    void TogglePaste(){
        if(pasteEnabled){DisablePaste();shareInfo.Text="快捷键已关闭 · 共享中";return;}
        if(share==null||!share.Ready||!Running||share.Stream!=streamProcess){
            MessageBox.Show(this,"请先在两端开启剪贴板，等左侧显示共享中。");return;
        }
        focusCallback=delegate(IntPtr hook,uint evt,IntPtr window,int obj,int child,uint tid,uint time){
            if(!pasteEnabled||IsDisposed||hook!=focusWatch)return;
            if(window!=lastWindow){DropHotkey();focusGeneration++;}
            RefreshPaste();
        };
        focusWatch=SetWinEventHook(3,3,IntPtr.Zero,focusCallback,0,0,0);
        if(focusWatch==IntPtr.Zero){DisablePaste();shareInfo.Text="无法跟踪窗口 · 请用工具栏粘贴";return;}
        pasteEnabled=true;
        shareInfo.Text="串流前台 Ctrl+V 确认已开启";
        RefreshPaste();
    }
    void RefreshPaste(){
        if(!pasteEnabled||replaying){DropHotkey();return;}
        var h=GetForegroundWindow();
        if(!CanPaste(pasteEnabled,share!=null&&share.Ready,Running&&share!=null&&share.Stream==streamProcess,
                h!=IntPtr.Zero&&h==lastWindow&&!closingStream,h==lastWindow&&IsVideo(h),replaying)){
            DropHotkey();return;
        }
        if(registered!=IntPtr.Zero||hotkeyError)return;
        if(RegisterHotKey(Handle,PasteHotkey,0x4002,0x56))registered=Handle;
        else{
            hotkeyError=true;
            shareInfo.Text="Ctrl+V 注册失败 · 请用工具栏粘贴";
        }
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x0312 && m.WParam==(IntPtr)PasteHotkey){
            if(registered!=IntPtr.Zero && pasteEnabled && Running && !replaying &&
               share!=null && share.Ready && share.Stream==streamProcess && GetForegroundWindow()==lastWindow)
                ConfirmPaste();
            return;
        }
        base.WndProc(ref m);
    }
    async void PasteAfterReceipt(Sharing session,uint revision){
        var target=session.Destination;
        var timer=session.PasteClock;
        var generation=focusGeneration;
        // A delayed acknowledgement must never paste into another window.
        while(share==session && timer.ElapsedMilliseconds<5000 && Control.ModifierKeys!=Keys.None){
            await Task.Delay(30);
        }
        if(IsDisposed||share!=session||timer!=session.PasteClock)return;
        if(timer.ElapsedMilliseconds>=5000||session.Requested!=null||generation!=focusGeneration||
           session.Focus!=focusGeneration||GetClipboardSequenceNumber()!=revision||target==IntPtr.Zero||
           target!=StreamWindow()||target!=GetForegroundWindow()||!IsVideo(target)){
            shareInfo.Text="焦点或内容变化，已取消粘贴";return;
        }
        try{
            replaying=true;DropHotkey();
            if(GetForegroundWindow()!=target)return;
            SendKeys.SendWait("^v");
            shareInfo.Text="对端已确认，已发送粘贴快捷键";
        }catch(Exception){shareInfo.Text="快捷键发送失败，请手动粘贴";}
        finally{replaying=false;if(!IsDisposed)RefreshPaste();}
    }
}
