using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;

partial class MyRemote {
    static Color Hex(string hex){return ColorTranslator.FromHtml("#"+hex);}
    static readonly Color ink=Hex("212226"),dim=Hex("575A60"),sky=Hex("43464C");
    static readonly Color paper=Color.White, canvas=Hex("F4F4F5"), field=Hex("F6F6F7"), edge=Hex("E0E0E2");
    static GraphicsPath Round(Rectangle r,int radius){
        var p=new GraphicsPath(); int d=radius*2;
        p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
    }
    static void Tile(Graphics g,Rectangle r,int radius,Color a,Color b,Color border,float angle=90){
        using(var path=Round(r,radius))
        using(var fill=new LinearGradientBrush(r,a,b,angle))
        using(var pen=new Pen(border)){g.FillPath(fill,path);g.DrawPath(pen,path);}
    }
    static void Shadow(Graphics g, Rectangle r,int radius){
        for(int i=4;i>0;i--){
            var q=r;q.Inflate(i,i);q.Offset(0,i);
            using(var path=Round(q,radius+i))
            using(var b=new SolidBrush(Color.FromArgb(3,24,24,26)))g.FillPath(b,path);
        }
    }
    static void Monitor(Graphics g,int x,int y,int w,bool online){
        int h=w*2/3;
        Tile(g,new Rectangle(x,y,w,h),4,Hex("FFFFFF"),Hex("DCDDE0"),Hex("52545A"),55);
        using(var pen=new Pen(dim,2)){
            g.DrawLine(pen,x+w/2,y+h,x+w/2,y+h+5);g.DrawLine(pen,x+w/4,y+h+5,x+3*w/4,y+h+5);
        }
        using(var b=new SolidBrush(online?Hex("268064"):Hex("89898E"))){
            g.FillEllipse(Brushes.White,x+w-7,y+h-7,12,12);g.FillEllipse(b,x+w-5,y+h-5,8,8);
        }
    }
    // Each button repaints its complete rectangle from the same image as the form.
    // Never depend on simulated transparency or a previous hover paint.
    abstract class SurfaceButton:Button {
        protected bool hover,down;
        protected SurfaceButton(){
            FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;
            Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.Opaque|
                     ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;down=false;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=e.Button==MouseButtons.Left;Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
        protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture){down=false;Invalidate();}}
        protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);hover=down=false;Invalidate();}
        protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode==Keys.Space){down=true;Invalidate();}}
        protected override void OnKeyUp(KeyEventArgs e){base.OnKeyUp(e);down=false;Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);down=false;Invalidate();}
        protected sealed override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;var window=Parent as MyRemote;
            if(window!=null)window.PaintSurface(g,Bounds);else g.Clear(paper);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            DrawFace(g);
        }
        protected abstract void DrawFace(Graphics g);
        protected void FocusRing(Graphics g,Rectangle r,Color color,int radius){
            if(!Focused||!ShowFocusCues)return;
            r.Inflate(-3,-3);
            using(var path=Round(r,radius))using(var pen=new Pen(color,1.3f))g.DrawPath(pen,path);
        }
        internal void SetTestState(int state){
            if(state==0)OnMouseLeave(EventArgs.Empty);
            else if(state==1)OnMouseEnter(EventArgs.Empty);
            else if(state==2)OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,5,5,0));
            else if(state==3)OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,5,5,0));
        }
    }
    void VerifyButtonPaint(){
        foreach(Control c in Controls){
            var button=c as SurfaceButton;
            if(button==null)continue;
            using(var bmp=new Bitmap(c.Width,c.Height)){
                int normal=0;
                foreach(int state in new[]{0,1,2,3,0}){
                    button.SetTestState(state);
                    button.DrawToBitmap(bmp,button.ClientRectangle);
                    foreach(int x in new[]{0,c.Width-1})
                        foreach(int y in new[]{0,c.Height-1})
                            if(bmp.GetPixel(x,y).ToArgb()!=backdrop.GetPixel(x+c.Left,y+c.Top).ToArgb())
                                throw new InvalidOperationException("Corner paint mismatch: "+button.Text+" / "+state);
                    if(state==0){
                        int pixel=bmp.GetPixel(9,button.Height/2).ToArgb();
                        if(normal!=0&&pixel!=normal)throw new InvalidOperationException("Hover residue: "+button.Text);
                        normal=pixel;
                    }
                }
            }
        }
    }
    sealed class SoftButton:SurfaceButton{
        public bool Primary;
        protected override void DrawFace(Graphics g){
            var r=new Rectangle(3,down?4:3,Width-7,Height-8);
            bool main=Primary&&Enabled;
            Color top=main?Hex(down?"171719":hover?"414246":"303135"):down?Hex("E7E7E9"):hover?Hex("F3F3F5"):paper;
            Color bottom=main?Hex(down?"111113":hover?"303135":"202124"):down?Hex("E7E7E9"):hover?Hex("EEEEF0"):Hex("FCFCFC");
            if(!down)Tile(g,new Rectangle(r.X,r.Y+2,r.Width,r.Height),10,Color.FromArgb(9,0,0,0),Color.FromArgb(main?29:12,0,0,0),Color.Transparent);
            Tile(g,r,10,top,bottom,main?bottom:hover?Hex("B9B9BD"):Hex("DADADD"));
            var text=!Enabled?Hex("79797D"):main?paper:ink;
            TextRenderer.DrawText(g,Text,Font,r,text,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
            FocusRing(g,r,text,7);
        }
    }
    SoftButton ButtonAt(string t,int x,int y,int w,Action action,bool primary=false){
        var b=Place(new SoftButton{Text=t,Primary=primary,Font=new Font("Microsoft YaHei UI",primary?11:9.5f,primary?FontStyle.Bold:FontStyle.Regular)},x,y,w,primary?53:44);
        b.Click+=delegate{status.ForeColor=sky;try{action();}catch(Exception ex){status.ForeColor=Color.Firebrick;status.Text=ex.Message;}};
        return b;
    }
    void Sidebar(){
        TextAt("遥映",112,19,127,19);
        TextAt("我的设备",42,100,130,13);
        ButtonAt("刷新",207,88,76,RefreshNetwork);
        devices=Place(new ListBox{ItemHeight=70,BorderStyle=BorderStyle.None,BackColor=paper,
            DrawMode=DrawMode.OwnerDrawFixed,IntegralHeight=false,AccessibleName="我的设备",Cursor=Cursors.Hand},34,145,252,249);
        devices.DrawItem+=delegate(object sender,DrawItemEventArgs e){
            if(e.Index<0||e.Index>=devices.Items.Count)return;
            var p=(Peer)devices.Items[e.Index];var b=e.Bounds;
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;using(var bg=new SolidBrush(devices.BackColor))g.FillRectangle(bg,b);
            bool sel=(e.State&DrawItemState.Selected)!=0;
            if(sel)Tile(g,new Rectangle(1,b.Top+2,b.Width-4,63),12,Hex("F6F6F7"),Hex("EFEFF1"),Hex("D7D7DA"),30);
            Monitor(g,13,b.Top+21,29,p.Online);
            var flags=TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g,p.Name,Font,new Rectangle(53,b.Top+11,b.Width-58,22),ink,flags);
            TextRenderer.DrawText(g,p.IP+"  ·  "+(p.Online?"在线":"离线"),localName.Font,new Rectangle(53,b.Top+36,b.Width-56,22),dim,flags);
            if((e.State&DrawItemState.Focus)!=0)using(var path=Round(new Rectangle(1,b.Y+2,b.Width-4,63),12))using(var pen=new Pen(sky))g.DrawPath(pen,path);
        };
        empty=TextAt("正在读取设备列表…",45,169,229,10);empty.Height=148;empty.BringToFront();
        networkState=TextAt("正在读取本机状态…",43,425,238,10);networkState.ForeColor=sky;
        localName=TextAt("",43,457,238,9);localName.Height=46;localName.AutoEllipsis=true;localName.UseMnemonic=false;
        login=ButtonAt("连接网络",40,511,240,LoginNetwork);login.Enabled=false;
    }
}
