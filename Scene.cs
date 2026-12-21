using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

partial class MyRemote {
    Bitmap backdrop;
    static void Spark(Graphics g, float x,float y,float r,Color c){
        using(var b=new SolidBrush(c))g.FillPolygon(b,new[]{new PointF(x,y-r),new PointF(x+r*.21f,y-r*.19f),new PointF(x+r*.78f,y),new PointF(x+r*.21f,y+r*.19f),new PointF(x,y+r),new PointF(x-r*.21f,y+r*.19f),new PointF(x-r*.78f,y),new PointF(x-r*.21f,y-r*.19f)});
    }
    static void Glow(Graphics g,int x,int y,int w,int h,Color c){
        using(var p=new GraphicsPath()){
            p.AddEllipse(x-w/2,y-h/2,w,h);
            using(var b=new PathGradientBrush(p)){b.CenterColor=c;b.SurroundColors=new[]{Color.FromArgb(0,c)};g.FillPath(b,p);}
        }
    }
    static void Landscape(Graphics g,Rectangle area){
        var saved=g.Save();
        using(var clip=Round(area,16))g.SetClip(clip);
        using(var b=new LinearGradientBrush(area,Hex("D4D5D8"),Hex("FCFCFC"),85))g.FillRectangle(b,area);
        Glow(g,888,149,186,176,Color.FromArgb(210,255,255,255));
        using(var b=new SolidBrush(Color.White))g.FillEllipse(b,864,122,48,48);
        var rng=new Random(31);
        for(int i=0;i<42;i++)g.FillEllipse(Brushes.White,rng.Next(590,976),rng.Next(83,191),1.5f,1.5f);
        Spark(g,792,120,7,Color.White);Spark(g,945,107,5,Color.White);Spark(g,826,156,4,Color.White);
        for(int i=0;i<4;i++){
            var pts=new PointF[72];
            int[] ridge={187,209,227,250};
            for(int j=0;j<70;j++){
                float x=310+j*10;
                float y=(float)(ridge[i]+Math.Sin(x*.036+i*1.7)*10+Math.Sin(x*.076+i)*4+rng.Next(5)-Math.Max(0,x-890)*.40);
                pts[j]=new PointF(x,y);
            }
            pts[70]=new PointF(1000,295);pts[71]=new PointF(306,295);
            var c=Hex(new[]{"D4D4D6","BABBBD","9A9B9E","797B80"}[i]);
            using(var b=new LinearGradientBrush(new Rectangle(310,ridge[i]-40,690,90),c,Hex("E7E7E9"),90))g.FillPolygon(b,pts);
            if(i>0)for(int j=38;j<67;j++){
                var pt=pts[j];int h=rng.Next(3,9)*i;
                if(i==3 && j>60)h+=rng.Next(6,24);
                pt.Y-=5;
                using(var brush=new SolidBrush(Color.FromArgb(195,c))){
                    for(int k=0;k<4;k++){
                        float y=pt.Y+6-h+k*h*.18f,w=h*(.08f+k*.033f);
                        g.FillPolygon(brush,new[]{new PointF(pt.X,y),new PointF(pt.X-w,y+h*.50f),new PointF(pt.X+w,y+h*.50f)});
                    }
                }
            }
        }
        using(var fade=new LinearGradientBrush(new Rectangle(315,78,665,204),Color.White,Color.Transparent,0f)){
            fade.InterpolationColors=new ColorBlend{Positions=new float[]{0,.51f,.71f,.93f,1},Colors=new[]{paper,paper,Color.FromArgb(225,paper),Color.FromArgb(12,paper),Color.FromArgb(0,paper)}};
            g.FillRectangle(fade,area);
        }
        g.Restore(saved);
        using(var border=Round(area,16))using(var pen=new Pen(edge))g.DrawPath(pen,border);
    }
    void PaintScene(Graphics g){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.Clear(canvas);
        foreach(var r in new[]{new Rectangle(22,78,276,497),new Rectangle(316,78,662,202),new Rectangle(316,298,662,277)}){
            Shadow(g,r,16);
            if(r.Y==78&&r.X>300)Landscape(g,r);
            else Tile(g,r,16,paper,paper,edge,25);
        }
        using(var pen=new Pen(edge)){
            g.DrawLine(pen,42,406,278,406);g.DrawLine(pen,342,510,950,510);
        }
        using(var input=typeof(MyRemote).Assembly.GetManifestResourceStream("yaoying.png"))
        using(var logo=Image.FromStream(input)){
            var save=g.Save();
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.DrawImage(logo,new Rectangle(26,11,83,52));
            g.Restore(save);
        }
        Tile(g,new Rectangle(344,163,236,38),10,Color.White,Color.White,Hex("D2D2D5"));
        foreach(int x in new[]{345,568,773}){
            int width=x==345?198:x==568?180:172;
            if(x!=345)Tile(g,new Rectangle(x,456,width,39),9,field,field,edge);
        }
        using(var b=new SolidBrush(dim))g.FillEllipse(b,345,537,7,7);
        Spark(g,42,606,6,dim);
    }
    protected override void OnPaintBackground(PaintEventArgs e){
        PaintSurface(e.Graphics,ClientRectangle);
    }
    void PaintSurface(Graphics g,Rectangle bounds){
        if(ClientSize.Width<950){g.Clear(canvas);return;}
        if(backdrop==null||backdrop.Size!=ClientSize){
            if(backdrop!=null)backdrop.Dispose();
            backdrop=new Bitmap(ClientSize.Width,ClientSize.Height);
            using(var bg=Graphics.FromImage(backdrop))PaintScene(bg);
        }
        g.DrawImageUnscaled(backdrop,-bounds.Left,-bounds.Top);
    }
    protected override void Dispose(bool disposing){
        if(disposing&&backdrop!=null){backdrop.Dispose();backdrop=null;}
        base.Dispose(disposing);
    }

    sealed class Selector : SurfaceButton {
        public string[] Items;
        int index;
        public event EventHandler SelectionChangeCommitted;
        public int SelectedIndex {get{return index;} set{index=value;Text=Items[value];Invalidate();}}
        public Selector(string[] options){
            Items=options;SelectedIndex=0;Cursor=Cursors.Hand;FlatStyle=FlatStyle.Flat;

            AccessibleRole=AccessibleRole.DropList;
        }
        void Pick(int i){
            SelectedIndex=i;
            if(SelectionChangeCommitted!=null)SelectionChangeCommitted(this,EventArgs.Empty);
        }
        protected override void OnClick(EventArgs e){
            var menu=new ContextMenuStrip{Font=Font,ShowImageMargin=false,ShowCheckMargin=true};
            for(int i=0;i<Items.Length;i++){
                int n=i;var item=new ToolStripMenuItem(Items[i]){Checked=i==index,AutoSize=false,Width=Width+5,Height=32};
                item.Click+=delegate{Pick(n);};menu.Items.Add(item);
            }
            menu.Closed+=delegate{BeginInvoke(new Action(menu.Dispose));};menu.Show(this,new Point(0,Height+4));
        }
        protected override bool ProcessCmdKey(ref Message m,Keys key){
            if(key==Keys.F4||key==(Keys.Alt|Keys.Down)){PerformClick();return true;}
            if(key==Keys.Up||key==Keys.Down){Pick(Math.Max(0,Math.Min(Items.Length-1,index+(key==Keys.Down?1:-1))));return true;}
            return base.ProcessCmdKey(ref m,key);
        }
        protected override void DrawFace(Graphics g){
            var r=new Rectangle(0,0,Width-1,Height-1);
            Color fill=down?Hex("E7E7EA"):hover?Hex("EFEFF1"):field;
            Tile(g,r,9,fill,fill,hover?Hex("BEBEC1"):edge);
            TextRenderer.DrawText(g,Text,Font,new Rectangle(10,0,Width-37,Height),ink,TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter);
            using(var p=new Pen(dim,1.6f))g.DrawLines(p,new[]{new Point(Width-23,17),new Point(Width-19,21),new Point(Width-15,17)});
            FocusRing(g,r,ink,6);
        }
    }
    sealed class StepButton:SurfaceButton{
        protected override void DrawFace(Graphics g){
            var r=new Rectangle(1,1,Width-3,Height-3);
            // Keep the stepper inside the numeric field. Drawing paper here used
            // to leave a bright square when the mouse crossed the plus or minus.
            Color fill=down?edge:hover?Hex("ECECEE"):field;
            Tile(g,r,7,fill,fill,hover?Hex("C9C9CC"):edge);
            int x=Width/2,y=Height/2;
            using(var p=new Pen(ink,1.4f)){
                g.DrawLine(p,x-5,y,x+5,y);
                if(Text=="+")g.DrawLine(p,x,y-5,x,y+5);
            }
            FocusRing(g,r,ink,4);
        }
    }
    Selector Choice(int x,int y,int w,params string[] labels){return Place(new Selector(labels),x,y,w+1,40);}
    NumericUpDown Number(int x,int w,int low,int high){
        var num=Place(new NumericUpDown{Minimum=low,Maximum=high,BorderStyle=BorderStyle.None,BackColor=field,ForeColor=ink,TextAlign=HorizontalAlignment.Center},x+39,466,w-78,25);
        num.Controls[0].Visible=false;
        foreach(int direction in new[]{-1,1}){
            int delta=direction;
            var b=Place(new StepButton{Text=delta<0?"−":"+",BackColor=field,ForeColor=sky,Cursor=Cursors.Hand},delta<0?x+4:x+w-36,460,32,31);
            b.FlatAppearance.BorderSize=0;
            b.Click+=delegate{num.Value=Math.Max(num.Minimum,Math.Min(num.Maximum,num.Value+delta));};
        }
        return num;
    }
}
