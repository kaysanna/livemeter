using System.Drawing.Drawing2D;

namespace LiveMeter;

// GUI-only tokens. Legacy reports and both overlays continue to use Theme unchanged.
static class GuiTheme
{
    public static readonly Color Bg=Color.FromArgb(16,17,21), Sidebar=Color.FromArgb(21,22,28), Surface=Color.FromArgb(27,29,37),
        Field=Color.FromArgb(20,22,29), Border=Color.FromArgb(43,46,58), Text=Color.FromArgb(243,241,250),
        Dim=Color.FromArgb(148,151,172), Accent=Color.FromArgb(193,162,255), Selected=Color.FromArgb(48,40,63),
        Hover=Color.FromArgb(37,39,50), Control=Color.FromArgb(35,37,48), Good=Color.FromArgb(120,223,186);
    // Translucent tokens for marks that sit on glass: they let the backdrop through instead of painting a gray slab.
    public static readonly Color Track=Color.FromArgb(22,255,255,255), SwitchOff=Color.FromArgb(40,255,255,255), Grid=Color.FromArgb(13,255,255,255),
        Hairline=Color.FromArgb(22,255,255,255), Chip=Color.FromArgb(38,113,215,193), Status=Color.FromArgb(26,120,223,186);
    public static void Card(Graphics g,RectangleF r,Color color,float radius=12,bool border=true)
    {
        if(GuiGlass.IsSurface(color)){GuiGlass.Panel(g,r,color,radius,border);return;}if(color==Chip||color==Status){GuiGlass.Tinted(g,r,color,radius);return;}GuiRaster.RoundRect(g,r,color,radius,border,Border);
    }

    public static void Fill(Graphics g,RectangleF r,float radius,Color color)=>Card(g,r,color,radius,false);
    public static void Apply(Control root)
    {
        if(root is ReportCardSurface || root is Hero)return;
        if(root is GlassControl gc)gc.Modern=true;
        if(root is Field f){f.Box.BackColor=Field;f.Box.ForeColor=Text;}
        foreach(Control child in root.Controls)Apply(child);
    }
    static readonly Dictionary<(float,int,bool),Font> fonts=new();
    public static Font Font(float px,int dpi,bool bold=false){var k=(px,dpi,bold);if(!fonts.TryGetValue(k,out var f))fonts[k]=f=new Font(bold?"Segoe UI Semibold":"Segoe UI",px*dpi/96f,FontStyle.Regular,GraphicsUnit.Pixel);return f;}
    public static void Label(Graphics g,string text,float px,Color color,RectangleF box,int dpi,bool bold=false,bool center=false)=>GuiRaster.Label(g,text,px,color,box,dpi,bold,center);
    public static void PointText(Graphics g,string text,float px,Color color,PointF point,int dpi,bool bold=false)=>GuiRaster.Text(g,text,px,color,point,dpi,bold);
    public static void TextAt(Graphics g,string text,float size,Color color,Rectangle box,int dpi,bool bold=false,bool center=false)
      => GuiRaster.Label(g,text,size,color,box,dpi,bold,center);
}

sealed class GuiNavigation : Control
{
    public static readonly string[] Names={"Damage","Buff uptime","Battles","Report","Clone Live Inv","CTL","Loadout"};
    int selected;
    public bool Vertical=true;
    public event Action<int> Changed;
    public int Selected {get=>selected;set{selected=value;Invalidate();}}
    public GuiNavigation(){DoubleBuffered=true;Cursor=Cursors.Hand;TabStop=true;AccessibleRole=AccessibleRole.PageTabList;SetStyle(ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);}
    Rectangle Item(int i)
    {
        float s=GuiScale.Dpi(DeviceDpi)/96f;
        return Vertical?new Rectangle((int)(13*s),(int)(i*49*s),Width-(int)(26*s),(int)(43*s)):
            new Rectangle((int)(i*91*s),0,(int)(84*s),Height);
    }
    protected override bool IsInputKey(Keys k)=>((k&Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right)||base.IsInputKey(k);
    protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode is Keys.Up or Keys.Left or Keys.Down or Keys.Right){Changed?.Invoke(Math.Clamp(selected+(e.KeyCode is Keys.Down or Keys.Right?1:-1),0,Names.Length-1));e.Handled=true;}}
    protected override void OnMouseDown(MouseEventArgs e){Focus();base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;for(int i=0;i<Names.Length;i++)if(Item(i).Contains(e.Location))Changed?.Invoke(i);}
    protected override void OnPaint(PaintEventArgs e)=>GuiRaster.WithSurface(e.Graphics,this,Vertical?GuiTheme.Sidebar:GuiTheme.Bg,PaintNavigation);
    void PaintNavigation(Graphics g)
    {
        GuiRaster.ClearSurface(g,Vertical?GuiTheme.Sidebar:GuiTheme.Bg);g.SmoothingMode=SmoothingMode.AntiAlias;float s=GuiScale.Dpi(DeviceDpi)/96f;
        for(int i=0;i<Names.Length;i++){
            var r=Vertical?new RectangleF(13*s,i*49*s,Width-26*s,43*s):new RectangleF(i*91*s,0,84*s,Height);if(!Vertical&&i!=selected)GuiTheme.Card(g,r,GuiTheme.Sidebar,6*s,false);if(i==selected)GuiTheme.Card(g,r,GuiTheme.Selected,(Vertical?9:6)*s,false);
            var color=i==selected?GuiTheme.Accent:GuiTheme.Dim;
            if(Vertical){if(i==selected)GuiTheme.Fill(g,new RectangleF(r.X,r.Y+r.Height/2-10*s,3*s,20*s),1*s,GuiTheme.Accent);
                GuiTheme.Label(g,(i+1).ToString("00"),12,color,new(26*s,i*49*s,22*s,43*s),GuiScale.Dpi(DeviceDpi),false,true);
                GuiTheme.Label(g,Names[i],15,color,new(58*s,i*49*s,145*s,43*s),GuiScale.Dpi(DeviceDpi),i==selected);
            }else GuiTheme.Label(g,i==1?"Buffs":Names[i],13,color,new(i*91*s,0,84*s,Height),GuiScale.Dpi(DeviceDpi),false,true);
        }
    }
}

sealed class GuiSwitch : GlassControl
{
    public bool Checked,DimWhenOff=true;public event Action Toggled;
    protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode is Keys.Space or Keys.Enter){Toggled?.Invoke();e.Handled=true;}}
    public GuiSwitch(string text){Text=text;Modern=true;GuiBackColor=GuiTheme.Sidebar;Cursor=Cursors.Hand;}
    protected override void OnMouseClick(MouseEventArgs e){base.OnMouseClick(e);if(e.Button==MouseButtons.Left)Toggled?.Invoke();}
    // Glass switch: a glass capsule track (accent glass when on) and a bright glass knob with its own rim.
    protected override void Paint2(Graphics g){
        float tx=(float)Math.Floor(Width/S)-44;
        GuiTheme.Label(g,Text,14,Checked||!DimWhenOff?GuiTheme.Text:GuiTheme.Dim,new(0,0,(tx-4)*S,32*S),GuiScale.Dpi(DeviceDpi));
        var track=new RectangleF(tx*S,5*S,42*S,22*S);
        if(Checked)GuiGlass.Branded(g,track,11*S);else GuiGlass.Panel(g,track,GuiTheme.Control,11*S);
        var knob=new RectangleF((tx+(Checked?22:3))*S,8*S,16*S,16*S);
        GuiGlass.Tinted(g,new RectangleF(knob.X,knob.Y+1*S,knob.Width,knob.Height),Color.FromArgb(60,0,0,0),8*S,false);
        GuiGlass.Tinted(g,knob,Checked?Color.FromArgb(245,255,255,255):Color.FromArgb(150,220,224,240),8*S);
    }
}
sealed class GuiSummary : GlassControl
{
    public (string label,string value)[] Values=Array.Empty<(string,string)>();
    public bool Compact;
    static readonly string[] Hints={"Across all team members","Current attempt","Combat time","Damage events"};
    public GuiSummary(){Modern=true;}
    protected override void Paint2(Graphics g){
        int count=Compact?Math.Min(2,Values.Length):Values.Length;float gap=(Compact?12:18)*S,w=(Width-gap*(count-1))/Math.Max(1,count);
        for(int i=0;i<count;i++){var r=new RectangleF(i*(w+gap),0,w,Height);GuiTheme.Card(g,r,GuiTheme.Surface,Compact?9*S:12*S);
            if(Compact)GuiTheme.PointText(g,i==0?"TEAM DAMAGE":Values[i].label,11,GuiTheme.Dim,new(r.X+13*S,12*S),GuiScale.Dpi(DeviceDpi));else GuiTheme.Label(g,Values[i].label,11,GuiTheme.Dim,new(r.X,12*S,r.Width,20*S),GuiScale.Dpi(DeviceDpi),true,true);
            if(Compact)GuiTheme.PointText(g,Values[i].value,25,i==1?GuiTheme.Accent:GuiTheme.Text,new(r.X+13*S,37*S),GuiScale.Dpi(DeviceDpi),true);else GuiTheme.Label(g,Values[i].value,30,i==1?GuiTheme.Accent:GuiTheme.Text,new(r.X,36*S,r.Width,44*S),GuiScale.Dpi(DeviceDpi),true,true);
            if(!Compact)GuiTheme.Label(g,Hints[i],12,GuiTheme.Dim,new(r.X,80*S,r.Width,22*S),GuiScale.Dpi(DeviceDpi),false,true);
        }
    }
}
sealed class GuiDamage : GlassControl
{
    List<Engine.DamageRow> rows=new();(double time,double dps)[] history=Array.Empty<(double,double)>();
    List<(double s,double e)> stunWindows=new();
    public bool Compact;public bool Empty=>rows.Count==0;public double Duration;
    public event Action ChooseFolder,Details;
    public GuiDamage(){Modern=true;}
    double paintedDuration=double.NaN;
    public void Update(List<Engine.DamageRow> next,(double time,double dps)[] timeline,List<(double s,double e)> stuns=null){var ordered=next.Where(r=>r.Name!="Team").OrderByDescending(r=>r.Damage).ToList();stuns??=new();if(paintedDuration==Duration&&rows.SequenceEqual(ordered)&&history.AsSpan().SequenceEqual(timeline)&&stunWindows.SequenceEqual(stuns))return;bool wasEmpty=Empty;rows=ordered;history=timeline;stunWindows=stuns.ToList();paintedDuration=Duration;Invalidate();if(wasEmpty!=Empty)FindForm()?.PerformLayout();}
    Rectangle emptyAction,detailsAction;
    protected override void OnMouseClick(MouseEventArgs e){base.OnMouseClick(e);if(e.Button!=MouseButtons.Left)return;if(Empty&&emptyAction.Contains(e.Location))ChooseFolder?.Invoke();else if(!Empty&&detailsAction.Contains(e.Location))Details?.Invoke();}
    static Color Accent(int i)=> (i%3) switch{0=>Color.FromArgb(245,167,215),1=>Color.FromArgb(255,177,139),_=>Color.FromArgb(141,172,248)};
    protected override void Paint2(Graphics g){
        float s=S,w=Width/s;RectangleF R(float x,float y,float ww,float hh)=>new(x*s,y*s,ww*s,hh*s);
        void T(float x,float y,float ww,float hh,string t,float px,Color c,bool bold=false,bool center=false)=>GuiTheme.Label(g,t,px,c,R(x,y,ww,hh),GuiScale.Dpi(DeviceDpi),bold,center);
        if(Empty){GuiTheme.Card(g,new(0,0,Width,Height),GuiTheme.Surface,14*s);float cx=w/2,top=(Height/s-334)/2;
            if(top<8)top=8;bool small=Height/s<420;if(small)top=24;
            if(!small)GuiBrand.Draw(g,R(cx-52,top,104,104));
            float title=small?top:top+136;T(20,title,w-40,40,"Waiting for the first hit",small?24:28,GuiTheme.Text,true,true);
            T(20,title+52,w-40,28,"Your team’s damage, buffs and skills will appear here.",small?13:16,GuiTheme.Dim,false,true);
            emptyAction=Rectangle.Round(R(cx-121,title+112,242,38));GuiTheme.Card(g,emptyAction,GuiTheme.Accent,8*s,false);T(cx-121,title+112,242,38,"Choose logs folder",14,GuiTheme.Bg,true,true);
            if(!small)T(20,title+174,w-40,24,"Already connected? Start an attack in the game.",13,GuiTheme.Dim,false,true);return;
        }
        if(Compact){for(int i=0;i<Math.Min(3,rows.Count);i++){var row=rows[i];float y=i*49;if(!GuiPortraits.Agent(g,row.Name,30,new PointF(10*s,y*s),GuiScale.Dpi(DeviceDpi))){var icon=Portraits.For(row.Name);if(icon!=null)g.DrawImage(icon,R(10,y,30,30));}GuiTheme.PointText(g,row.Name,14,GuiTheme.Text,new(55*s,(y+4)*s),GuiScale.Dpi(DeviceDpi),true);GuiTheme.Fill(g,R(194,y+11,w-331,7),3*s,GuiTheme.Track);GuiTheme.Fill(g,R(194,y+11,Math.Max(3,(float)Math.Floor((w-331)*row.Share/100)),7),3*s,Accent(i));GuiTheme.PointText(g,$"{row.Share:0.00}%",14,Accent(i),new((w-100)*s,(y+4)*s),GuiScale.Dpi(DeviceDpi));}return;}
        T(0,0,400,36,"Team contribution",19,GuiTheme.Text,true);detailsAction=Rectangle.Round(R(w-148,4,144,28));GuiTheme.Card(g,detailsAction,GuiTheme.Chip,14*s,false);T(w-148,4,144,28,"This attempt",12,GuiTheme.Accent,true,true);
        GuiTheme.Card(g,R(0,46,w,257),GuiTheme.Surface,12*s);
        for(int i=0;i<Math.Min(3,rows.Count);i++){var row=rows[i];float y=66+i*74;var color=Accent(i);if(!GuiPortraits.Agent(g,row.Name,42,new PointF(20*s,y*s),GuiScale.Dpi(DeviceDpi))){var icon=Portraits.For(row.Name);if(icon!=null)g.DrawImage(icon,R(20,y,42,42));}GuiTheme.PointText(g,row.Name,16,GuiTheme.Text,new(78*s,(y+1)*s),GuiScale.Dpi(DeviceDpi),true);GuiTheme.PointText(g,"Damage share",11,GuiTheme.Dim,new(78*s,(y+26)*s),GuiScale.Dpi(DeviceDpi));
            float bw=w-576;GuiTheme.Fill(g,R(252,y+17,bw,9),4*s,GuiTheme.Track);GuiTheme.Fill(g,R(252,y+17,Math.Max(4,bw*(float)(row.Share/100)),9),4*s,color);
            T(w-300,y,160,42,row.Damage>=1e6?$"{row.Damage/1e6:0.00}M":row.Damage.ToString("N0"),17,GuiTheme.Text,true);T(w-116,y,90,42,$"{row.Share:0.00}%",15,color,true);}
        GuiTheme.PointText(g,"DPS over time",19,GuiTheme.Text,new(0,332*s),GuiScale.Dpi(DeviceDpi),true);GuiTheme.PointText(g,$"Team  ·  {Duration:0} sec",12,GuiTheme.Dim,new((w-160)*s,335*s),GuiScale.Dpi(DeviceDpi));
        var mint=Color.FromArgb(113,215,193);
        GuiLines.Draw(g,new[]{((double)w-240,344d),((double)w-222,344d)},GuiTheme.Accent,2);
        GuiTheme.PointText(g,"DPS",11,GuiTheme.Dim,new((w-215)*s,335*s),GuiScale.Dpi(DeviceDpi));
        GuiTheme.Card(g,R(0,373,w,260),GuiTheme.Surface,12*s);
        const double plotLeft=76,plotTop=401,plotBottom=574;double plotRight=w-24,plotWidth=plotRight-plotLeft;
        foreach(var (start,end) in stunWindows) {
            float x=(float)(plotLeft+Math.Clamp(start/Math.Max(.5,Duration),0,1)*plotWidth);
            float right=(float)(plotLeft+Math.Clamp(end/Math.Max(.5,Duration),0,1)*plotWidth);
            if(right<=x)continue;
            var band=R(x,(float)plotTop,right-x,(float)(plotBottom-plotTop));
            using(var wash=new LinearGradientBrush(band,Color.FromArgb(24,mint),Color.FromArgb(4,mint),LinearGradientMode.Vertical))g.FillRectangle(wash,band);
            GuiLines.Draw(g,new[]{((double)x,plotTop),((double)right,plotTop)},Color.FromArgb(115,mint),2);
            if(right-x>=52) {
                GuiTheme.Fill(g,R((x+right)/2-23,(float)plotTop+8,46,17),5*s,Color.FromArgb(44,113,215,193));
                GuiRaster.Label(g,"STUN",9,mint,R((x+right)/2-23,(float)plotTop+8,46,17),GuiScale.Dpi(DeviceDpi),true,true);
            }
        }
        double peak=history.Length>0?Math.Max(1,history.Max(p=>p.dps)):1;
        double unit=Math.Pow(10,Math.Floor(Math.Log10(peak)));
        double max=new[]{1d,2d,5d,10d}.First(n=>n*unit>=peak)*unit;
        string DpsTick(double value)=>value>=1e9?(value/1e9).ToString("0.##")+"B":value>=1e6?(value/1e6).ToString("0.##")+"M":value>=1e3?(value/1e3).ToString("0.##")+"K":value.ToString("0.##");
        for(int i=0;i<5;i++){
            double y=plotTop+i*(plotBottom-plotTop)/4;
            GuiLines.Draw(g,new[]{(plotLeft,y),(plotRight,y)},i==4?GuiTheme.Border:GuiTheme.Grid);
            GuiRaster.Label(g,DpsTick(max*(4-i)/4),10,GuiTheme.Dim,R(8,(float)y-12,58,24),GuiScale.Dpi(DeviceDpi),false,false,true);
        }
        double step=new[]{1d,2d,5d,10d,15d,30d,60d,120d,300d,600d,1200d,3600d}.FirstOrDefault(t=>t>=Duration/5);
        if(step==0)step=Math.Pow(10,Math.Ceiling(Math.Log10(Math.Max(1,Duration/5))));
        var ticks=Enumerable.Range(0,(int)(Duration/step)+1).Select(i=>i*step).ToList();
        if(Duration-ticks[^1]>step*.45)ticks.Add(Duration);
        else if(ticks.Count>1)ticks[^1]=Duration;
        foreach(double t in ticks) {
            double pos=plotLeft+t/Math.Max(.5,Duration)*plotWidth;
            GuiLines.Draw(g,new[]{(pos,plotBottom),(pos,plotBottom+4)},GuiTheme.Border);
            float x=(float)Math.Clamp(pos-30,plotLeft,plotRight-60);
            int seconds=(int)Math.Round(t);
            GuiRaster.Label(g,$"{seconds/60:00}:{seconds%60:00}",10,GuiTheme.Dim,R(x,585,60,24),GuiScale.Dpi(DeviceDpi),false,t>0&&t<Duration,t==Duration);
        }
        if(history.Length>1){
            var pts=history.Select(p=>(plotLeft+Math.Clamp(p.time/Math.Max(.5,Duration),0,1)*plotWidth,plotBottom-p.dps/max*(plotBottom-plotTop))).ToArray();
            var area=pts.Select(p=>new PointF((float)p.Item1*s,(float)p.Item2*s)).ToList();
            area.Add(new((float)pts[^1].Item1*s,(float)plotBottom*s));area.Add(new((float)pts[0].Item1*s,(float)plotBottom*s));
            var state=g.Save();try {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using var fill=new LinearGradientBrush(R((float)plotLeft,(float)plotTop,(float)plotWidth,(float)(plotBottom-plotTop)),Color.FromArgb(48,GuiTheme.Accent),Color.FromArgb(2,GuiTheme.Accent),LinearGradientMode.Vertical);
                g.FillPolygon(fill,area.ToArray());
            }finally{g.Restore(state);}
            GuiLines.Draw(g,pts,Color.FromArgb(25,GuiTheme.Accent),6);
            GuiLines.Draw(g,pts,GuiTheme.Accent,2);
        }

    }
}

// Scroll the editor without reserving native scrollbar gutters that shift the approved layout.
sealed class GuiScrollHost : Panel,IMessageFilter
{
    Control content;readonly Control scrollStrip;int minW,minH,rightGap,offset;bool dragging;float dragAnchor;
    public GuiScrollHost(){scrollStrip=new ScrollStrip(this);Controls.Add(scrollStrip);DoubleBuffered=true;BackColor=GuiTheme.Bg;TabStop=true;Application.AddMessageFilter(this);}
    public void SetContent(Control c,int width,int height,int gap){content=c;minW=width;minH=height;rightGap=gap;Fit();}
    void Fit(){if(content==null)return;offset=Math.Clamp(offset,0,Math.Max(0,minH-Height));bool compact=content is CtlTab tab&&tab.CompactGui;content.SetBounds(0,compact?0:-offset,Math.Max(minW,ClientSize.Width-rightGap),compact?ClientSize.Height:Math.Max(minH,ClientSize.Height));if(compact)((CtlTab)content).SetGuiScrollOffset((int)(offset/(GuiScale.Dpi(DeviceDpi)/96f)));scrollStrip.SetBounds(Math.Max(0,Width-(int)Math.Ceiling(14*GuiScale.Dpi(DeviceDpi)/96f)),0,(int)Math.Ceiling(14*GuiScale.Dpi(DeviceDpi)/96f),Height);scrollStrip.Visible=minH>Height;scrollStrip.BringToFront();scrollStrip.Invalidate();Invalidate();}
    protected override void OnResize(EventArgs e){base.OnResize(e);Fit();}
    bool OwnsControl(Control c){for(;c!=null;c=c.Parent)if(c==this)return true;return false;}
    public bool PreFilterMessage(ref Message m){if(m.Msg!=0x20a||!Visible||content==null)return false;var target=Control.FromChildHandle(m.HWnd);if(!OwnsControl(target)||!ClientRectangle.Contains(PointToClient(Cursor.Position)))return false;if(target is Table t&&t.CanScrollGui)return false;int delta=(short)((long)m.WParam>>16);ScrollBy(-delta/2);return true;}
    void ScrollBy(int delta){offset=Math.Clamp(offset+delta,0,Math.Max(0,minH-Height));Fit();}
    protected override void OnMouseWheel(MouseEventArgs e){ScrollBy(-e.Delta/2);base.OnMouseWheel(e);}
    (bool Compact,float Top,float Length,float Thumb) Track()
    {
        float s=GuiScale.Dpi(DeviceDpi)/96f;bool compact=content is CtlTab tab&&tab.CompactGui;
        float top=compact?109*s:0,length=compact?Math.Max(1,Height-top-19*s):Height;
        float visible=compact?Math.Max(1,Height-top):Height,total=compact?Math.Max(1,minH-top):Math.Max(1,minH);
        float thumb=Math.Min(length,Math.Max((compact?40:24)*s,length*visible/total));return(compact,top,length,thumb);
    }
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left&&e.X>Width-14*GuiScale.Dpi(DeviceDpi)/96f&&minH>Height){var track=Track();if(track.Compact&&(e.Y<track.Top||e.Y>track.Top+track.Length))return;float thumbTop=track.Top+(track.Length-track.Thumb)*offset/Math.Max(1,minH-Height);dragAnchor=e.Y>=thumbTop&&e.Y<=thumbTop+track.Thumb?e.Y-thumbTop:track.Thumb/2;dragging=true;Capture=true;Drag(e.Y);}}
    void Drag(int y){var track=Track();offset=Math.Clamp((int)Math.Round((y-track.Top-dragAnchor)/Math.Max(1,track.Length-track.Thumb)*(minH-Height)),0,Math.Max(0,minH-Height));Fit();}
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(dragging)Drag(e.Y);}
    protected override void OnMouseUp(MouseEventArgs e){dragging=false;Capture=false;base.OnMouseUp(e);}
    protected override void OnMouseCaptureChanged(EventArgs e){if(!Capture)dragging=false;base.OnMouseCaptureChanged(e);}
    protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);GuiRaster.WithSurface(e.Graphics,this,GuiTheme.Bg,g=>{if(minH<=Height)return;float s=GuiScale.Dpi(DeviceDpi)/96f;var track=Track();float y=track.Top+(track.Length-track.Thumb)*offset/Math.Max(1,minH-Height);GuiTheme.Fill(g,new(Width-10*s,track.Top,4*s,track.Length),2*s,GuiTheme.Border);GuiTheme.Fill(g,new(Width-10*s,y,4*s,track.Thumb),2*s,GuiTheme.Accent);});}
    sealed class ScrollStrip : Control{
        readonly GuiScrollHost owner;
        public ScrollStrip(GuiScrollHost owner){this.owner=owner;DoubleBuffered=true;TabStop=false;}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);owner.OnMouseDown(new MouseEventArgs(e.Button,e.Clicks,owner.Width-Width+e.X,e.Y,e.Delta));}
        protected override void OnPaint(PaintEventArgs e){GuiRaster.WithSurface(e.Graphics,this,GuiTheme.Bg,g=>{float s=GuiScale.Dpi(DeviceDpi)/96f;var t=owner.Track();float y=t.Top+(t.Length-t.Thumb)*owner.offset/Math.Max(1,owner.minH-owner.Height);GuiTheme.Fill(g,new(Width-10*s,t.Top,4*s,t.Length),2*s,GuiTheme.Border);GuiTheme.Fill(g,new(Width-10*s,y,4*s,t.Thumb),2*s,GuiTheme.Accent);});}
    }
    protected override void Dispose(bool disposing){if(disposing)Application.RemoveMessageFilter(this);base.Dispose(disposing);}
}

sealed class GuiWindowButton : Control
{
    bool hot;readonly string glyph;
    public void PerformGuiClick()=>OnClick(EventArgs.Empty);
    public Color Back=GuiTheme.Bg;
    public GuiWindowButton(string glyph){this.glyph=glyph;DoubleBuffered=true;Cursor=Cursors.Hand;TabStop=true;AccessibleName=glyph=="×"?"Close":glyph=="□"?"Maximize or restore":"Minimize";AccessibleRole=AccessibleRole.PushButton;}
    protected override void OnMouseEnter(EventArgs e){hot=true;Invalidate();base.OnMouseEnter(e);}protected override void OnMouseLeave(EventArgs e){hot=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode is Keys.Enter or Keys.Space){OnClick(EventArgs.Empty);e.Handled=true;}}
    // Icons are drawn as strokes centered on the button, not as font glyphs: each glyph sits at a different
    // height in the font, which is what put the three of them out of line.
    protected override void OnPaint(PaintEventArgs e)=>GuiRaster.WithSurface(e.Graphics,this,Back,g=>{
        float s=GuiScale.Dpi(DeviceDpi)/96f;bool close=glyph=="×",max=glyph=="□";
        if(hot){var r=new RectangleF(0,0,Width,Height);if(close)GuiGlass.Tinted(g,r,Color.FromArgb(200,196,58,82),6*s);else GuiGlass.Panel(g,r,GuiTheme.Hover,6*s);}
        var state=g.Save();
        try{
            g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;
            float cx=(float)Math.Round(Width/2f),cy=(float)Math.Round(Height/2f),half=(float)Math.Round(5*s),w=Math.Max(1,(float)Math.Round(1.2f*s));
            using var pen=new Pen(hot?GuiTheme.Text:GuiTheme.Dim,w){StartCap=LineCap.Round,EndCap=LineCap.Round};
            if(close){g.DrawLine(pen,cx-half,cy-half,cx+half,cy+half);g.DrawLine(pen,cx-half,cy+half,cx+half,cy-half);}
            else if(max){pen.StartCap=pen.EndCap=LineCap.Flat;using var path=Theme.Round(new RectangleF(cx-half+.5f,cy-half+.5f,half*2-1,half*2-1),1.5f*s);g.DrawPath(pen,path);}
            else g.DrawLine(pen,cx-half,cy,cx+half,cy);
        }finally{g.Restore(state);}
    });
}

sealed class GuiMenuRenderer : ToolStripProfessionalRenderer
{
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)=>GuiRaster.WithSurface(e.Graphics,e.ToolStrip,e.TextRectangle,e.Item.Selected?GuiTheme.Hover:GuiTheme.Surface,g=>GuiRaster.Label(g,e.Text,14,e.Item.Enabled?GuiTheme.Text:GuiTheme.Dim,new(Point.Empty,e.TextRectangle.Size),GuiScale.Dpi(e.ToolStrip.DeviceDpi)));
}
