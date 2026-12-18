using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;

partial class MyRemote {
    static Color Hex(string hex){return ColorTranslator.FromHtml("#"+hex);}
    static readonly Color ink=Hex("163761"),dim=Hex("486587"),sky=Hex("2366BE");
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
            using(var b=new SolidBrush(Color.FromArgb(5,34,86,152)))g.FillPath(b,path);
        }
    }
    static void Monitor(Graphics g,int x,int y,int w,bool online){
        int h=w*2/3;
        Tile(g,new Rectangle(x,y,w,h),4,Hex("6BABFE"),Hex("265FC6"),Hex("346FCA"),55);
        using(var pen=new Pen(Hex("3167BE"),2)){
            g.DrawLine(pen,x+w/2,y+h,x+w/2,y+h+5);g.DrawLine(pen,x+w/4,y+h+5,x+3*w/4,y+h+5);
        }
        using(var b=new SolidBrush(online?Hex("0DA478"):Hex("8699B2"))){
            g.FillEllipse(Brushes.White,x+w-7,y+h-7,12,12);g.FillEllipse(b,x+w-5,y+h-5,8,8);
        }
    }
    static void Illustration(Graphics g){
        var save=g.Save();g.TranslateTransform(799,103);
        using(var glow=new SolidBrush(Color.FromArgb(72,255,255,255))){
            g.FillEllipse(glow,0,0,151,151);g.FillEllipse(glow,-29,26,94,94);
        }
        g.RotateTransform(-6);
        var r=new Rectangle(2,28,125,82);Shadow(g,r,10);
        Tile(g,r,10,Color.White,Hex("B7D7FF"),Color.White);
        var screen=new Rectangle(8,34,113,69);
        Tile(g,screen,6,Hex("87D8FF"),Hex("3966DF"),Hex("A0C9FE"),40);
        var ss=g.Save();
        using(var path=Round(screen,6))g.SetClip(path);
        using(var brush=new SolidBrush(Color.FromArgb(135,203,250,255)))
            g.FillPolygon(brush,new[]{new Point(5,96),new Point(50,52),new Point(107,110),new Point(3,111)});
        using(var brush=new SolidBrush(Hex("3575E6")))
            g.FillPolygon(brush,new[]{new Point(22,109),new Point(92,50),new Point(155,109)});
        g.FillEllipse(Brushes.White,72,43,10,10);g.Restore(ss);
        Tile(g,new Rectangle(44,110,40,8),3,Hex("E6F6FF"),Hex("A6C9F7"),Hex("CCEBFF"));
        Tile(g,new Rectangle(31,118,66,5),2,Color.White,Hex("C5DBFD"),Color.White);
        g.RotateTransform(12);
        Tile(g,new Rectangle(108,60,51,51),14,Hex("59BBFF"),Hex("224DD7"),Hex("DFF6FF"),55);
        using(var pen=new Pen(Color.White,4)){
            pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
            g.DrawLine(pen,124,94,143,76);g.DrawLines(pen,new[]{new Point(127,76),new Point(143,76),new Point(143,92)});
        }
        g.Restore(save);
    }
    protected override void OnPaintBackground(PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var b=new LinearGradientBrush(ClientRectangle,Hex("D2E9FF"),Hex("F2F8FF"),36))g.FillRectangle(b,ClientRectangle);
        if(ClientSize.Width<950)return;
        foreach(var r in new[]{new Rectangle(22,78,276,497),new Rectangle(316,78,662,202),new Rectangle(316,298,662,277)}){
            Shadow(g,r,20);
            Tile(g,r,20,Hex("FCFEFF"),r.Y==78&&r.X>300?Hex("C6E3FF"):Hex("F8FBFF"),Color.White,25);
        }
        using(var pen=new Pen(Hex("DAE8F6"))){
            g.DrawLine(pen,42,406,278,406);g.DrawLine(pen,342,498,950,498);
        }
        Illustration(g);
        Monitor(g,30,23,34,true);
    }
    sealed class SoftButton:Button{
        bool hover,down;
        public bool Primary;
        public SoftButton(){
            FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;
            BackColor=Color.Transparent;Cursor=Cursors.Hand;DoubleBuffered=true;
            FlatAppearance.MouseOverBackColor=Color.Transparent;FlatAppearance.MouseDownBackColor=Color.Transparent;
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;down=false;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            var r=new Rectangle(3,down?4:2,Width-7,Height-8);
            bool main=Primary&&Enabled;
            Color top=main?Hex(hover?"3A99FF":"3289F5"):Hex(hover?"F5FBFF":"FFFFFF");
            Color bottom=main?Hex(down?"153EAD":"1A58CF"):Hex(down?"CDDEF5":hover?"D9EDFF":"EBF4FF");
            if(!down)Tile(g,new Rectangle(r.X,r.Y+3,r.Width,r.Height),11,Color.FromArgb(15,41,94,156),Color.FromArgb(main?60:22,33,84,148),Color.Transparent);
            Tile(g,r,11,top,bottom,main?Hex("265CD4"):Hex(hover?"81B4F9":"C1D9F3"));
            using(var pen=new Pen(Color.FromArgb(120,255,255,255)))g.DrawLine(pen,r.X+10,r.Y+1,r.Right-10,r.Y+1);
            TextRenderer.DrawText(g,Text,Font,r,!Enabled?dim:main?Color.White:Hex("224E84"),
                TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
            if(Focused&&ShowFocusCues){r.Inflate(-5,-5);ControlPaint.DrawFocusRectangle(g,r);}
        }
    }
    SoftButton ButtonAt(string t,int x,int y,int w,Action action,bool primary=false){
        var b=Place(new SoftButton{Text=t,Primary=primary,Font=new Font("Microsoft YaHei UI",primary?11:9.5f,primary?FontStyle.Bold:FontStyle.Regular)},x,y,w,primary?53:44);
        b.Click+=delegate{status.ForeColor=sky;try{action();}catch(Exception ex){status.ForeColor=Color.Firebrick;status.Text=ex.Message;}};
        return b;
    }
    void Sidebar(){
        TextAt("MyRemote",76,17,210,18);
        TextAt("我的设备",42,100,130,13);
        ButtonAt("刷新",207,88,76,RefreshNetwork);
        devices=Place(new ListBox{ItemHeight=70,BorderStyle=BorderStyle.None,BackColor=Hex("FAFDFF"),
            DrawMode=DrawMode.OwnerDrawFixed,IntegralHeight=false,AccessibleName="我的设备",Cursor=Cursors.Hand},34,145,252,249);
        devices.DrawItem+=delegate(object sender,DrawItemEventArgs e){
            if(e.Index<0||e.Index>=devices.Items.Count)return;
            var p=(Peer)devices.Items[e.Index];var b=e.Bounds;
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;using(var bg=new SolidBrush(devices.BackColor))g.FillRectangle(bg,b);
            bool sel=(e.State&DrawItemState.Selected)!=0;
            if(sel)Tile(g,new Rectangle(1,b.Top+2,b.Width-4,63),12,Hex("E9F6FF"),Hex("D4E8FF"),Hex("94BFFB"),30);
            Monitor(g,13,b.Top+21,29,p.Online);
            var flags=TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g,p.Name,Font,new Rectangle(53,b.Top+11,b.Width-58,22),ink,flags);
            TextRenderer.DrawText(g,p.IP+"  ·  "+(p.Online?"在线":"离线"),localName.Font,new Rectangle(53,b.Top+36,b.Width-56,22),dim,flags);
            if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
        };
        empty=TextAt("正在读取设备列表…",45,169,229,10);empty.Height=148;empty.BringToFront();
        networkState=TextAt("正在读取本机状态…",43,425,238,10);networkState.ForeColor=sky;
        localName=TextAt("",43,457,238,9);localName.Height=46;localName.AutoEllipsis=true;localName.UseMnemonic=false;
        login=ButtonAt("连接网络",40,511,240,LoginNetwork);login.Enabled=false;
    }
}
