using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;

partial class MyRemote {
    static Color Hex(string hex){return ColorTranslator.FromHtml("#"+hex);}
    static readonly Color ink=Hex("314B5C"),dim=Hex("506674"),sky=Hex("356779");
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
        Tile(g,new Rectangle(x,y,w,h),4,Hex("B0DDE3"),Hex("6598AE"),Hex("487891"),55);
        using(var pen=new Pen(Hex("56869A"),2)){
            g.DrawLine(pen,x+w/2,y+h,x+w/2,y+h+5);g.DrawLine(pen,x+w/4,y+h+5,x+3*w/4,y+h+5);
        }
        using(var b=new SolidBrush(online?Hex("27987C"):Hex("8699B2"))){
            g.FillEllipse(Brushes.White,x+w-7,y+h-7,12,12);g.FillEllipse(b,x+w-5,y+h-5,8,8);
        }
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
            Color top=main?Hex(hover?"A8DCE2":"D5F0EC"):Hex(hover?"FCFFFD":"FFFFFF");
            Color bottom=main?Hex(down?"79B9BC":"94D4C8"):Hex(down?"C8E3DC":hover?"D8EEE5":"E5F2ED");
            if(!down)Tile(g,new Rectangle(r.X,r.Y+3,r.Width,r.Height),11,Color.FromArgb(15,41,94,156),Color.FromArgb(main?60:22,33,84,148),Color.Transparent);
            Tile(g,r,11,top,bottom,main?Hex("63AEA5"):Hex(hover?"8CBBAF":"C0D8D7"));
            using(var pen=new Pen(Color.FromArgb(120,255,255,255)))g.DrawLine(pen,r.X+10,r.Y+1,r.Right-10,r.Y+1);
            TextRenderer.DrawText(g,Text,Font,r,!Enabled?dim:main?Hex("154C50"):Hex("405C6B"),
                TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
            if(Focused&&ShowFocusCues){r.Inflate(-5,-5);using(var p=new Pen(sky,1.3f))g.DrawRectangle(p,r);}
        }
    }
    SoftButton ButtonAt(string t,int x,int y,int w,Action action,bool primary=false){
        var b=Place(new SoftButton{Text=t,Primary=primary,Font=new Font("Microsoft YaHei UI",primary?11:9.5f,primary?FontStyle.Bold:FontStyle.Regular)},x,y,w,primary?53:44);
        b.Click+=delegate{status.ForeColor=sky;try{action();}catch(Exception ex){status.ForeColor=Color.Firebrick;status.Text=ex.Message;}};
        return b;
    }
    void Sidebar(){
        TextAt("MyRemote",77,18,178,18);
        TextAt("我的设备",42,100,130,13);
        ButtonAt("刷新",207,88,76,RefreshNetwork);
        devices=Place(new ListBox{ItemHeight=70,BorderStyle=BorderStyle.None,BackColor=Hex("FCFDFC"),
            DrawMode=DrawMode.OwnerDrawFixed,IntegralHeight=false,AccessibleName="我的设备",Cursor=Cursors.Hand},34,145,252,249);
        devices.DrawItem+=delegate(object sender,DrawItemEventArgs e){
            if(e.Index<0||e.Index>=devices.Items.Count)return;
            var p=(Peer)devices.Items[e.Index];var b=e.Bounds;
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;using(var bg=new SolidBrush(devices.BackColor))g.FillRectangle(bg,b);
            bool sel=(e.State&DrawItemState.Selected)!=0;
            if(sel)Tile(g,new Rectangle(1,b.Top+2,b.Width-4,63),12,Hex("E3F2F7"),Hex("D8EEE6"),Hex("98C4C5"),30);
            Monitor(g,13,b.Top+21,29,p.Online);
            var flags=TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g,p.Name,Font,new Rectangle(53,b.Top+11,b.Width-58,22),ink,flags);
            TextRenderer.DrawText(g,p.IP+"  ·  "+(p.Online?"在线":"离线"),localName.Font,new Rectangle(53,b.Top+36,b.Width-56,22),dim,flags);
            if((e.State&DrawItemState.Focus)!=0)using(var pen=new Pen(sky))g.DrawRectangle(pen,1,b.Y+2,b.Width-4,b.Height-5);
        };
        empty=TextAt("正在读取设备列表…",45,169,229,10);empty.Height=148;empty.BringToFront();
        networkState=TextAt("正在读取本机状态…",43,425,238,10);networkState.ForeColor=sky;
        localName=TextAt("",43,457,238,9);localName.Height=46;localName.AutoEllipsis=true;localName.UseMnemonic=false;
        login=ButtonAt("连接网络",40,511,240,LoginNetwork);login.Enabled=false;
    }
}
