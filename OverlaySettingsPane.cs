using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace LiveMeter;

// Overlay customization. A rail on the left picks the module; the page shows only the settings
// that apply to it, grouped into cards. Changes reach the open overlays at once; number fields
// are written to disk a moment after the last change instead of on every spinner tick.
sealed class OverlaySettingsPane : Form
{
    internal static readonly (OverlayModule Module,string Name,string Group,string About)[] Pages={
        (OverlayModule.Actions,"Action history","OVERLAY V2","Your recent inputs, newest first."),
        (OverlayModule.Skills,"Skill counters","OVERLAY V2","How often each agent's key moves land."),
        (OverlayModule.Procs,"Anomaly procs","OVERLAY V2","Anomaly and disorder triggers in the fight."),
        (OverlayModule.Buffs,"Disc buffs","BUFF OVERLAY","Disc set uptime for each agent."),
        (OverlayModule.Summary,"Team summary","BUFF OVERLAY","Team DPS and total damage."),
    };
    readonly OverlayPreferences prefs;
    readonly Func<Engine> engine;
    readonly float s;
    readonly ModuleRail rail;
    readonly PageHeader header;
    readonly MeshPanel body=new(GuiTheme.Bg){Dock=DockStyle.Fill};
    int scrollY,contentHeight;bool draggingThumb;int dragOffset;
    readonly WheelFilter wheel;
    readonly List<Card> cards=new();
    readonly List<Action> loaders=new();
    readonly TextLabel status=new(GuiTheme.Surface){Px=13,Ink=GuiTheme.Dim};
    readonly System.Windows.Forms.Timer saveTimer=new(){Interval=300};
    readonly GuiDialogButton reset;
    // Names below are read by tests/OverlayCustomizationChecks.
    readonly Stepper rows;
    readonly CheckList content;
    readonly Choice agentPick,skillPick;
    readonly GuiDialogButton addSkill,rename,originalName;
    readonly Field rowName;
    readonly List<string> contentKeys=new();
    readonly Dictionary<string,int> agentIds=new();
    readonly Dictionary<string,string> skillKeys=new();
    bool arranging;
    OverlayModule current=OverlayModule.Actions;
    bool loading;
    OverlayOptions O=>prefs[current];
    bool Linked=>IsLinked(prefs,current);
    internal static bool IsLinked(OverlayPreferences p,OverlayModule m)=>(m==OverlayModule.Procs&&!p.SplitEffects)||(m==OverlayModule.Summary&&!p.SplitBuffs);
    bool Is(params OverlayModule[] modules)=>modules.Contains(current);
    int P(float v)=>(int)Math.Round(v*s);

    public OverlaySettingsPane(OverlayPreferences prefs,Func<Engine> engine,float scale=0)
    {
        this.prefs=prefs;this.engine=engine;s=scale>0?scale:GuiScale.Dpi(DeviceDpi)/96f;
        Text="Overlay settings";StartPosition=FormStartPosition.CenterParent;ShowInTaskbar=false;
        FormBorderStyle=FormBorderStyle.Sizable;MinimizeBox=false;MaximizeBox=false;AutoScaleMode=AutoScaleMode.None;
        Font=new Font("Segoe UI",14*s,GraphicsUnit.Pixel);BackColor=GuiTheme.Bg;ForeColor=GuiTheme.Text;
        ClientSize=new(P(940),P(780));MinimumSize=SizeFromClientSize(new(P(760),P(520)));KeyPreview=true;

        rail=new ModuleRail(prefs,s){Dock=DockStyle.Left,Width=P(236)};rail.Selected+=SelectModule;
        header=new PageHeader(s){Dock=DockStyle.Top,Height=P(92)};
        var footer=new MeshPanel(GuiTheme.Surface){Dock=DockStyle.Bottom,Height=P(68),TopLine=true};
        reset=new GuiDialogButton("Reset to default",GuiScale.Dpi(DeviceDpi),false);var done=new GuiDialogButton("Done",GuiScale.Dpi(DeviceDpi),true){DialogResult=DialogResult.OK};
        footer.Controls.AddRange(new Control[]{status,reset,done});
        footer.Resize+=(_,_)=>{int h=P(38),y=(footer.Height-h)/2;done.SetBounds(footer.Width-P(24)-P(120),y,P(120),h);reset.SetBounds(done.Left-P(12)-P(172),y,P(172),h);status.SetBounds(P(24),y,Math.Max(0,reset.Left-P(40)),h);};
        var page=new MeshPanel(GuiTheme.Bg){Dock=DockStyle.Fill};
        page.Controls.Add(body);page.Controls.Add(header);page.Controls.Add(footer);
        Controls.Add(page);Controls.Add(rail);
        AcceptButton=done;CancelButton=done;
        reset.Click+=(_,_)=>ResetModule();
        saveTimer.Tick+=(_,_)=>Flush();
        FormClosing+=(_,_)=>Flush();
        body.Resize+=(_,_)=>ArrangeCards();Shown+=(_,_)=>ArrangeCards();DpiChanged+=(_,_)=>ArrangeCards();body.Paint+=(_,e)=>PaintThumb(e.Graphics);
        body.MouseDown+=(_,e)=>{var t=Thumb();if(e.Button==MouseButtons.Left&&!t.IsEmpty){if(t.Contains(e.Location))dragOffset=e.Y-t.Y;else{dragOffset=t.Height/2;DragThumb(e.Y);}draggingThumb=true;body.Capture=true;}};
        body.MouseMove+=(_,e)=>{if(draggingThumb)DragThumb(e.Y);};
        body.MouseUp+=(_,_)=>{draggingThumb=false;body.Capture=false;};
        // The page scrolls itself: native scrolling copied old glass pixels around and left torn
        // backgrounds, and wheel input went to whatever field was under the cursor.
        wheel=new WheelFilter(this);Application.AddMessageFilter(wheel);FormClosed+=(_,_)=>Application.RemoveMessageFilter(wheel);

        // ---- Visibility
        var visibility=AddCard("VISIBILITY");
        visibility.Wide(Switch(()=>current switch{
                OverlayModule.Actions=>"Show action history",OverlayModule.Skills=>"Show skill counters",
                OverlayModule.Procs=>Linked?"Show procs under the skill counters":"Show anomaly procs",
                OverlayModule.Buffs=>"Show disc buffs",_=>Linked?"Show team summary in the buff window":"Show team summary"},
            ()=>O.Enabled,v=>O.Enabled=v),34);
        visibility.Wide(Switch(()=>"Anomaly procs get their own window",()=>prefs.SplitEffects,v=>prefs.SplitEffects=v),34,()=>Is(OverlayModule.Skills,OverlayModule.Procs));
        visibility.Wide(Switch(()=>"Team summary gets its own window",()=>prefs.SplitBuffs,v=>prefs.SplitBuffs=v),34,()=>Is(OverlayModule.Buffs,OverlayModule.Summary));
        visibility.Hint(()=>current==OverlayModule.Procs?"Placement, size and look follow the skill counters window. Give procs their own window to set them separately."
            :"Placement, size and look follow the disc buffs window. Give the summary its own window to set it separately.",()=>Linked);
        visibility.Wide(Switch(()=>"Lock position",()=>O.Locked,v=>O.Locked=v),34,()=>!Linked);
        visibility.Wide(Switch(()=>"Click through to the game",()=>O.ClickThrough,v=>O.ClickThrough=v),34,()=>!Linked);
        visibility.Hint(()=>"A locked or click-through overlay ignores the mouse. Close it with the sidebar switch.",()=>!Linked&&(O.Locked||O.ClickThrough));

        // ---- Position
        var position=AddCard("POSITION",()=>!Linked);
        var display=Pick();var monitors=new List<string>{"Same monitor as LiveMeter"};monitors.AddRange(Screen.AllScreens.Select(x=>$"{Pretty(x)}  ·  {x.Bounds.Width} × {x.Bounds.Height}"));display.SetItems(monitors);
        loaders.Add(()=>display.Selected=monitors[Math.Max(0,Array.FindIndex(Screen.AllScreens,x=>x.DeviceName==O.Screen)+1)]);
        display.Changed+=()=>{if(loading)return;int i=monitors.IndexOf(display.Selected);O.Screen=i>0?Screen.AllScreens[i-1].DeviceName:"";O.Positioned=true;Changed(true);};
        position.Row("Monitor",display,300);
        var align=Pick();align.SetItems(new[]{"Left edge","Center","Right edge"});
        loaders.Add(()=>align.Selected=O.Align=="Center"?"Center":O.Align=="Right"?"Right edge":"Left edge");
        align.Changed+=()=>{if(loading)return;O.Align=align.Selected=="Center"?"Center":align.Selected=="Right edge"?"Right":"Left";O.Positioned=true;Changed(true);};
        position.Row("Anchored by its",align,300);
        position.Row("Across the screen (%)",Number(0,100,1,()=>(decimal)(O.X*100),v=>{O.X=(double)v/100;O.Positioned=true;}),160);
        position.Row("Down the screen (%)",Number(0,100,1,()=>(decimal)(O.Y*100),v=>{O.Y=(double)v/100;O.Positioned=true;}),160);
        position.Wide(Switch(()=>"Grow upward from the anchor",()=>O.GrowUp,v=>{O.GrowUp=v;O.Positioned=true;}),34);
        position.Hint(()=>"Dragging an overlay updates these values. The anchor stays put while rows come and go.");

        // ---- Size and layout
        var layout=AddCard("SIZE AND LAYOUT",()=>!Linked);
        layout.Row("Size (%)",Number(50,200,0,()=>(decimal)(O.Scale*100),v=>O.Scale=(double)v/100),160);
        layout.Row("Opacity (%)",Number(20,100,0,()=>(decimal)(O.Opacity*100),v=>O.Opacity=(double)v/100),160);
        rows=Number(0,20,0,()=>O.MaxRows,v=>O.MaxRows=(int)v);
        layout.Row("Row limit (0 = no limit)",rows,160,()=>current!=OverlayModule.Summary);
        layout.Row("Keep inputs for (seconds)",Number(1,30,1,()=>(decimal)O.HistorySeconds,v=>O.HistorySeconds=(double)v),160,()=>current==OverlayModule.Actions);
        layout.Row("Columns",Number(1,2,0,()=>O.Columns,v=>O.Columns=(int)v),160,()=>current==OverlayModule.Buffs);
        layout.Wide(Switch(()=>"Keep a fixed height (steady OBS capture)",()=>O.FixedHeight,v=>O.FixedHeight=v),34,()=>current!=OverlayModule.Summary);
        layout.Wide(Switch(()=>"Most recently used first",()=>O.MostRecentFirst,v=>O.MostRecentFirst=v),34,()=>Is(OverlayModule.Skills,OverlayModule.Procs));

        // ---- Display
        var look=AddCard("DISPLAY",()=>!Linked&&current!=OverlayModule.Summary);
        look.Wide(Switch(()=>"Show counts and stacks",()=>O.ShowCounts,v=>O.ShowCounts=v),34,()=>current!=OverlayModule.Actions);
        look.Wide(Switch(()=>"Show character portraits",()=>O.ShowPortraits,v=>O.ShowPortraits=v),34);
        look.Wide(Switch(()=>"Only show buffs that are active",()=>O.ActiveOnly,v=>O.ActiveOnly=v),34,()=>current==OverlayModule.Buffs);

        // ---- Content
        var list=AddCard("CONTENT",()=>current!=OverlayModule.Summary);
        agentPick=Pick();agentIds["All agents"]=0;foreach(var a in OverlayCatalog.Agents.Values.OrderBy(a=>a.Name))agentIds.TryAdd(a.Name,a.Id);
        agentPick.SetItems(agentIds.Keys,"All agents");
        agentPick.Changed+=()=>{if(!loading)ShowPage();};
        list.Row("Agent",agentPick,300,()=>current==OverlayModule.Skills);
        skillPick=Pick();addSkill=Button("Add");
        list.Row("Add a skill",skillPick,220,()=>current==OverlayModule.Skills&&Filter>0,addSkill,80);
        list.Hint(()=>Filter==0?"Pick an agent to add any of their skills as an extra counter.":"Recommended counters follow your team. Added skills always stay listed.",()=>current==OverlayModule.Skills);
        content=new CheckList(s);
        list.Hint(()=>current switch{OverlayModule.Procs=>"Untick a proc to hide it.",OverlayModule.Buffs=>"Untick an agent or a buff to hide it. Buffs are listed once a fight has data.",_=>"Untick a row to hide it from the overlay."});
        list.Wide(content,240);
        rowName=new Field("Custom name"){Modern=true,GuiBackColor=GuiTheme.Surface};rowName.Box.MaxLength=80;
        rename=Button("Rename");originalName=Button("Reset");
        list.Row("Name of selected row",rowName,160,()=>current==OverlayModule.Skills,rename,96,originalName,80);

        content.Toggled+=(i,on)=>{if(loading)return;string key=contentKeys[i];if(on)O.Hidden.Remove(key);else{O.Hidden.Add(key);O.Added.Remove(key);}Persist();};
        content.SelectedIndexChanged+=(_,_)=>{int i=content.SelectedIndex;rowName.Box.Text=i<0||current!=OverlayModule.Skills?"":O.Labels.GetValueOrDefault(contentKeys[i],OverlayCatalog.AvailableCounters.TryGetValue(contentKeys[i],out var m)?m.Label:content.Items[i].ToString());};
        addSkill.Click+=(_,_)=>{if(current!=OverlayModule.Skills||!skillKeys.TryGetValue(skillPick.Selected,out var key))return;O.Added.Add(key);O.Hidden.Remove(key);Persist();ShowPage();content.SelectedIndex=contentKeys.IndexOf(key);};
        rename.Click+=(_,_)=>Rename(false);originalName.Click+=(_,_)=>Rename(true);
        rowName.Box.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){Rename(false);e.SuppressKeyPress=true;}};

        foreach(var card in cards)body.Controls.Add(card);
        HandleCreated+=(_,_)=>{int on=1,caption=GuiTheme.Bg.R|GuiTheme.Bg.G<<8|GuiTheme.Bg.B<<16;DwmSetWindowAttribute(Handle,20,ref on,4);DwmSetWindowAttribute(Handle,35,ref caption,4);};
        SelectModule(OverlayModule.Actions);
    }
    int Filter=>agentIds.GetValueOrDefault(agentPick.Selected??"");
    static string Pretty(Screen screen)=>(screen.Primary?"Main display":screen.DeviceName.TrimStart('\\','.'));

    internal void SelectModule(OverlayModule module){Flush();current=module;rail.Current=module;scrollY=0;ShowPage();}

    void ShowPage()
    {
        loading=true;
        var page=Pages.First(p=>p.Module==current);header.Title=page.Name;header.About=page.About;header.Invalidate();
        reset.Text="Reset "+page.Name.ToLowerInvariant();
        foreach(var load in loaders)load();
        FillContent();
        status.Text=prefs.Error.Length>0?prefs.Error:"Changes apply right away.";
        loading=false;
        ArrangeCards();rail.Invalidate();
    }
    void FillContent()
    {
        contentKeys.Clear();content.BeginUpdate();content.Clear();
        void Add(string key,string label){contentKeys.Add(key);content.Add(label,!O.Hidden.Contains(key));}
        if(current is OverlayModule.Actions or OverlayModule.Buffs)
            foreach(var agent in OverlayCatalog.Agents.Values.OrderBy(a=>a.Name))Add("agent:"+agent.Name,agent.Name);
        if(current==OverlayModule.Skills){
            int filter=Filter;
            foreach(var agent in OverlayCatalog.Agents.Values.Where(a=>filter==0||a.Id==filter).OrderBy(a=>a.Name)){
                foreach(var move in agent.Major)Add(move.Key,agent.Name+"  ·  "+O.Labels.GetValueOrDefault(move.Key,move.Label));
                foreach(var key in O.Added.Where(k=>!agent.Major.Any(m=>m.Key==k)&&OverlayCatalog.AvailableCounters.TryGetValue(k,out var move)&&move.Ids[0]/1000==agent.Id))
                    Add(key,agent.Name+"  ·  "+O.Labels.GetValueOrDefault(key,OverlayCatalog.AvailableCounters[key].Label)+"  (added)");
            }
            skillKeys.Clear();
            foreach(var m in OverlayCatalog.AvailableCounters.Values.Where(m=>filter>0&&m.Ids[0]/1000==filter).OrderBy(m=>m.Name)){
                string name=m.Name;for(int n=2;skillKeys.ContainsKey(name);n++)name=$"{m.Name} ({n})";skillKeys[name]=m.Key;
            }
            skillPick.SetItems(skillKeys.Keys);
        }
        // Common labels are listed even before a fight so the page is useful when idle.
        if(current==OverlayModule.Procs)
            foreach(var name in new[]{"Burn","Shock","Shatter","Assault","Corruption","Disorder","Polarity Disorder","Vortex","Abloom","Luminize","Frostburn"})Add("proc:"+name,name);
        if(current==OverlayModule.Buffs)
            foreach(var b in engine().SetUptimes().DistinctBy(b=>b.Agent+":"+b.Set+":"+b.Part))Add(b.Agent+":"+b.Set+":"+b.Part,b.Agent+"  ·  "+b.Set+"  ·  "+b.Part);
        content.EndUpdate();rowName.Box.Text="";
    }
    void ArrangeCards()
    {
        if(arranging||body.ClientSize.Width<=0)return;
        arranging=true;Freeze(true);
        int pad=P(24),gap=P(16),y=P(4),width=Math.Max(P(360),body.ClientSize.Width-pad*2);
        foreach(var card in cards){
            card.Visible=card.Arrange(width,out int height);
            if(!card.Visible)continue;
            card.Tag=new Rectangle(pad,y,width,height);y+=height+gap;
        }
        contentHeight=y+P(8);
        PlaceCards();Freeze(false);arranging=false;
    }
    int MaxScroll=>Math.Max(0,contentHeight-body.ClientSize.Height);
    void PlaceCards()
    {
        scrollY=Math.Clamp(scrollY,0,MaxScroll);
        foreach(var card in cards)if(card.Visible&&card.Tag is Rectangle r)card.SetBounds(r.X,r.Y-scrollY,r.Width,r.Height);
    }
    internal void ScrollTo(int y)
    {
        int next=Math.Clamp(y,0,MaxScroll);if(next==scrollY)return;
        scrollY=next;Freeze(true);PlaceCards();Freeze(false);
    }
    // Moves happen with drawing switched off, then the page repaints once, so nothing tears mid-scroll.
    void Freeze(bool on)
    {
        if(!body.IsHandleCreated){if(!on)body.Invalidate(true);return;}
        SendMessage(body.Handle,0x000B,on?IntPtr.Zero:(IntPtr)1,IntPtr.Zero);
        if(!on)RedrawWindow(body.Handle,IntPtr.Zero,IntPtr.Zero,0x0001|0x0004|0x0080|0x0100|0x0400);
    }
    Rectangle Thumb()
    {
        int h=body.ClientSize.Height;if(contentHeight<=h||h<=0)return Rectangle.Empty;
        int track=h-P(16),size=Math.Max(P(40),track*h/contentHeight),top=P(8)+(int)((track-size)*(scrollY/(double)MaxScroll));
        return new Rectangle(body.ClientSize.Width-P(14),top,P(6),size);
    }
    void DragThumb(int mouseY)
    {
        int h=body.ClientSize.Height,track=h-P(16),size=Thumb().Height;if(size==0||track<=size)return;
        ScrollTo((int)((mouseY-dragOffset-P(8))/(double)(track-size)*MaxScroll));
    }
    void PaintThumb(Graphics g)
    {
        var t=Thumb();if(t.IsEmpty)return;g.SmoothingMode=SmoothingMode.AntiAlias;
        using var path=new GraphicsPath();float d=t.Width;
        path.AddArc(t.X,t.Y,d,d,180,180);path.AddArc(t.X,t.Bottom-d,d,d,0,180);path.CloseFigure();
        using var fill=new SolidBrush(Color.FromArgb(draggingThumb?110:70,GuiTheme.Text));g.FillPath(fill,path);
    }
    // Wheel anywhere over the page scrolls the page; a long content list scrolls first, then hands over.
    sealed class WheelFilter : IMessageFilter
    {
        readonly OverlaySettingsPane pane;public WheelFilter(OverlaySettingsPane pane)=>this.pane=pane;
        public bool PreFilterMessage(ref Message m)
        {
            if(m.Msg!=0x020A||!pane.Visible||!pane.body.IsHandleCreated||Form.ActiveForm!=pane)return false;
            var at=Cursor.Position;if(!pane.body.RectangleToScreen(pane.body.ClientRectangle).Contains(at))return false;
            int delta=(short)((long)m.WParam>>16);
            if(Control.FromHandle(m.HWnd) is CheckList list&&list.RectangleToScreen(list.ClientRectangle).Contains(at)){
                int visible=Math.Max(1,list.ClientSize.Height/list.ItemHeight);
                if(delta>0?list.TopIndex>0:list.TopIndex+visible<list.Items.Count)return false;
            }
            pane.ScrollTo(pane.scrollY-Math.Sign(delta)*Math.Max(1,Math.Abs(delta)/120)*pane.P(64));return true;
        }
    }
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h,IntPtr rect,IntPtr region,uint flags);
    void Changed(bool now)
    {
        if(loading)return;
        rail.Invalidate();
        if(now){Persist();ShowPage();return;}
        status.Text="Saving…";saveTimer.Stop();saveTimer.Start();
    }
    void Persist(){saveTimer.Stop();prefs.Save();status.Text=prefs.Error.Length>0?prefs.Error:"Saved.";rail.Invalidate();}
    internal void Flush(){if(saveTimer.Enabled)Persist();}
    void ResetModule()
    {
        saveTimer.Stop();prefs.Reset(current);
        // Defaults are unplaced; give them the legacy spot so the fields show real values.
        OverlayWindowState.PlaceUnpositioned(prefs,Screen.FromControl(Owner??this).Bounds);prefs.Save();
        ShowPage();status.Text=prefs.Error.Length>0?prefs.Error:Pages.First(p=>p.Module==current).Name+" is back to its default.";
    }
    void Rename(bool original)
    {
        if(current!=OverlayModule.Skills||content.SelectedIndex<0)return;
        string key=contentKeys[content.SelectedIndex];
        if(original||string.IsNullOrWhiteSpace(rowName.Box.Text))O.Labels.Remove(key);else O.Labels[key]=rowName.Box.Text.Trim();
        Persist();ShowPage();content.SelectedIndex=contentKeys.IndexOf(key);
    }

    Card AddCard(string title,Func<bool> show=null){var card=new Card(title,s){Applies=show??(()=>true)};cards.Add(card);return card;}
    GuiSwitch Switch(Func<string> text,Func<bool> get,Action<bool> set)
    {
        var sw=new GuiSwitch(text()){GuiBackColor=GuiTheme.Surface,DimWhenOff=false};
        loaders.Add(()=>{sw.Text=text();sw.Checked=get();sw.Invalidate();});
        sw.Toggled+=()=>{if(loading)return;sw.Checked=!sw.Checked;sw.Invalidate();set(sw.Checked);Persist();ShowPage();};
        return sw;
    }
    Stepper Number(int min,int max,int decimals,Func<decimal> get,Action<decimal> set)
    {
        var n=new Stepper(min,max,decimals);
        loaders.Add(()=>n.Value=get());
        n.ValueChanged+=()=>{if(loading)return;set(n.Value);Changed(false);};
        return n;
    }
    Choice Pick()=>new(){Modern=true,GuiBackColor=GuiTheme.Surface};
    GuiDialogButton Button(string text)=>new(text,GuiScale.Dpi(DeviceDpi),false);
    protected override void Dispose(bool disposing){if(disposing)saveTimer.Dispose();base.Dispose(disposing);}
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);

    /// <summary>A rounded surface with a small heading and rows that hide when they don't apply.</summary>
    sealed class Card : Panel
    {
        readonly float s;readonly string title;
        readonly List<(Control label,Control field,float width,Func<bool> show,(Control c,float w)[] extras,float height,bool hint)> rows=new();
        public Func<bool> Applies=()=>true;
        int P(float v)=>(int)Math.Round(v*s);
        public Card(string title,float s){this.title=title;this.s=s;DoubleBuffered=true;ResizeRedraw=true;BackColor=GuiTheme.Bg;}
        public void Row(string label,Control field,float width,Func<bool> show=null,params object[] extras)
        {
            var l=new TextLabel(GuiTheme.Surface){Text=label};
            var more=new List<(Control,float)>();for(int i=0;i+1<extras.Length;i+=2)more.Add(((Control)extras[i],Convert.ToSingle(extras[i+1])));
            Controls.Add(l);Controls.Add(field);foreach(var (c,_) in more)Controls.Add(c);
            rows.Add((l,field,width,show,more.ToArray(),34,false));
        }
        public void Wide(Control c,float height,Func<bool> show=null){Controls.Add(c);rows.Add((null,c,0,show,Array.Empty<(Control,float)>(),height,false));}
        public void Hint(Func<string> text,Func<bool> show=null)
        {
            var l=new TextLabel(GuiTheme.Surface){Px=13,Ink=GuiTheme.Dim,Wrap=true,Tag=text};
            Controls.Add(l);rows.Add((null,l,0,show,Array.Empty<(Control,float)>(),0,true));
        }
        public bool Arrange(int width,out int height)
        {
            height=0;
            if(!Applies()){foreach(Control c in Controls)c.Visible=false;return false;}
            int pad=P(20),y=P(44),inner=width-pad*2,labelWidth=(int)(inner*.44),any=0;
            foreach(var r in rows){
                bool on=r.show?.Invoke()??true;
                if(r.label!=null)r.label.Visible=on;r.field.Visible=on;foreach(var (c,_) in r.extras)c.Visible=on;
                if(!on)continue;any++;
                if(r.hint){
                    var l=(TextLabel)r.field;l.Text=((Func<string>)l.Tag)();
                    int h=TextLabel.Lines(l.Text,l.Px,inner/s).Count*P(TextLabel.LineHeight);
                    l.SetBounds(pad,y,inner,h);y+=h+P(10);any--;continue;
                }
                int rowH=r.field is CheckList list?Math.Clamp(list.Items.Count*list.ItemHeight+P(4),P(96),P(300)):P(r.height);
                if(r.label==null){
                    r.field.SetBounds(pad,y,inner,rowH);
                }else{
                    r.label.SetBounds(pad,y,labelWidth-P(12),rowH);
                    int extrasWidth=r.extras.Sum(e=>P(e.w)+P(8));
                    int fieldWidth=Math.Max(P(60),Math.Min(P(r.width),inner-labelWidth-extrasWidth));
                    int x=pad+labelWidth;
                    r.field.SetBounds(x,y+(rowH-P(32))/2,fieldWidth,P(32));x+=fieldWidth+P(8);
                    foreach(var (c,w) in r.extras){c.SetBounds(x,y+(rowH-P(32))/2,P(w),P(32));x+=P(w)+P(8);}
                }
                y+=rowH+P(8);
            }
            height=y+P(10);return any>0;
        }
        protected override void OnPaint(PaintEventArgs e)=>GuiRaster.WithSurface(e.Graphics,this,GuiTheme.Bg,g=>{
            GuiRaster.ClearSurface(g,GuiTheme.Bg);g.SmoothingMode=SmoothingMode.AntiAlias;
            GuiTheme.Card(g,new RectangleF(0,0,Width,Height),GuiTheme.Surface,12*s);
            GuiTheme.Label(g,title,11.5f,GuiTheme.Accent,new RectangleF(P(20),P(14),Width-P(40),P(20)),GuiScale.Dpi(DeviceDpi),true);
        });
    }

    sealed class PageHeader : Control
    {
        readonly float s;public string Title="",About="";
        public PageHeader(float s){this.s=s;DoubleBuffered=true;ResizeRedraw=true;}
        protected override void OnPaint(PaintEventArgs e)=>GuiRaster.WithSurface(e.Graphics,this,GuiTheme.Bg,g=>{
            GuiRaster.ClearSurface(g,GuiTheme.Bg);
            GuiTheme.PointText(g,Title,26,GuiTheme.Text,new PointF(24*s,22*s),GuiScale.Dpi(DeviceDpi),true);
            GuiTheme.PointText(g,About,14,GuiTheme.Dim,new PointF(24*s,60*s),GuiScale.Dpi(DeviceDpi));
        });
    }

    /// <summary>The module list: two groups, a highlight on the open page, and each module's current state.</summary>
    sealed class ModuleRail : Control
    {
        readonly OverlayPreferences prefs;readonly float s;OverlayModule current;int hover=-1;
        public event Action<OverlayModule> Selected;
        public OverlayModule Current{get=>current;set{current=value;Invalidate();}}
        public ModuleRail(OverlayPreferences prefs,float s){this.prefs=prefs;this.s=s;DoubleBuffered=true;ResizeRedraw=true;Cursor=Cursors.Hand;TabStop=true;SetStyle(ControlStyles.Selectable,true);}
        IEnumerable<(int index,RectangleF box,string group)> Items()
        {
            float y=96;string group=null;
            for(int i=0;i<Pages.Length;i++){
                string heading=null;if(Pages[i].Group!=group){group=Pages[i].Group;y+=i==0?0:14;heading=group;y+=26;}
                yield return (i,new RectangleF(12*s,y*s,Width-24*s,54*s),heading);y+=58;
            }
        }
        (string text,Color color) State(OverlayModule m)
        {
            var o=prefs[m];
            if(!o.Enabled)return ("Hidden",GuiTheme.Dim);
            if(m==OverlayModule.Procs&&!prefs.SplitEffects)return ("Shown with skill counters",GuiTheme.Dim);
            if(m==OverlayModule.Summary&&!prefs.SplitBuffs)return ("Shown with disc buffs",GuiTheme.Dim);
            return ("Shown",GuiTheme.Good);
        }
        protected override void OnMouseMove(MouseEventArgs e){int next=Items().FirstOrDefault(x=>x.box.Contains(e.Location),(-1,default,null)).index;if(next!=hover){hover=next;Invalidate();}base.OnMouseMove(e);}
        protected override void OnMouseLeave(EventArgs e){hover=-1;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){Focus();foreach(var item in Items())if(item.box.Contains(e.Location))Selected?.Invoke(Pages[item.index].Module);base.OnMouseDown(e);}
        protected override bool IsInputKey(Keys k)=>(k&Keys.KeyCode) is Keys.Up or Keys.Down||base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode is Keys.Up or Keys.Down){int i=Array.FindIndex(Pages,p=>p.Module==current);Selected?.Invoke(Pages[Math.Clamp(i+(e.KeyCode==Keys.Down?1:-1),0,Pages.Length-1)].Module);e.Handled=true;}base.OnKeyDown(e);}
        protected override void OnPaint(PaintEventArgs e)=>GuiRaster.WithSurface(e.Graphics,this,GuiTheme.Sidebar,g=>{
            GuiRaster.ClearSurface(g,GuiTheme.Sidebar);g.SmoothingMode=SmoothingMode.AntiAlias;
            GuiLines.Draw(g,new[]{((double)Width/s-1,0d),((double)Width/s-1,(double)Height/s)},GuiTheme.Hairline);
            GuiTheme.PointText(g,"Overlays",22,GuiTheme.Text,new PointF(24*s,24*s),GuiScale.Dpi(DeviceDpi),true);
            GuiTheme.PointText(g,"Pick a module to customize",13,GuiTheme.Dim,new PointF(24*s,58*s),GuiScale.Dpi(DeviceDpi));
            foreach(var (index,box,group) in Items()){
                if(group!=null)GuiTheme.Label(g,group,11,GuiTheme.Dim,new RectangleF(24*s,box.Y-24*s,box.Width,20*s),GuiScale.Dpi(DeviceDpi),true);
                var page=Pages[index];bool on=page.Module==current;
                if(on)GuiTheme.Card(g,box,GuiTheme.Selected,9*s,false);else if(index==hover)GuiTheme.Card(g,box,GuiTheme.Hover,9*s,false);
                if(on)GuiTheme.Fill(g,new RectangleF(box.X,box.Y+box.Height/2-11*s,3*s,22*s),1*s,GuiTheme.Accent);
                GuiTheme.Label(g,page.Name,15,on?GuiTheme.Accent:GuiTheme.Text,new RectangleF(box.X+16*s,box.Y+6*s,box.Width-24*s,24*s),GuiScale.Dpi(DeviceDpi),on);
                var (text,color)=State(page.Module);
                GuiTheme.Fill(g,new RectangleF(box.X+16*s,box.Y+35*s,6*s,6*s),3*s,color);
                GuiTheme.Label(g,text,12,GuiTheme.Dim,new RectangleF(box.X+28*s,box.Y+28*s,box.Width-36*s,20*s),GuiScale.Dpi(DeviceDpi));
            }
            GuiTheme.Label(g,"Saved automatically",12,GuiTheme.Dim,new RectangleF(24*s,Height-40*s,Width-48*s,20*s),GuiScale.Dpi(DeviceDpi));
        });
    }

    /// <summary>A panel that shows the window's glass mesh under the given surface token.</summary>
    sealed class MeshPanel : Panel
    {
        readonly Color token;public bool TopLine;
        public MeshPanel(Color token){this.token=token;DoubleBuffered=true;ResizeRedraw=true;BackColor=token;}
        [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd,string app,string list);
        // Dark scrollbar, like the app's other scrolling lists.
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);SetWindowTheme(Handle,"DarkMode_Explorer",null);}
        protected override void OnPaintBackground(PaintEventArgs e)=>GuiRaster.WithSurface(e.Graphics,this,token,g=>{
            GuiRaster.ClearSurface(g,token);
            if(TopLine)GuiLines.Draw(g,new[]{(0d,0d),((double)Width/(GuiScale.Dpi(DeviceDpi)/96f),0d)},GuiTheme.Hairline);
        });
    }

    /// <summary>Text painted on the same glass surface as its card, single line or wrapped.</summary>
    sealed class TextLabel : Control
    {
        public const float LineHeight=19;
        readonly Color token;public float Px=14;public Color Ink=GuiTheme.Text;public bool Wrap;
        public TextLabel(Color token){this.token=token;DoubleBuffered=true;TabStop=false;SetStyle(ControlStyles.ResizeRedraw,true);}
        protected override void OnTextChanged(EventArgs e){Invalidate();base.OnTextChanged(e);}
        public static List<string> Lines(string text,float px,float width)
        {
            var lines=new List<string>();string line="";
            foreach(var word in (text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries)){
                string next=line.Length==0?word:line+" "+word;
                if(line.Length>0&&GuiRaster.AdvanceWidth(next,px)>width){lines.Add(line);line=word;}else line=next;
            }
            if(line.Length>0)lines.Add(line);return lines;
        }
        protected override void OnPaint(PaintEventArgs e)=>GuiRaster.WithSurface(e.Graphics,this,token,g=>{
            GuiRaster.ClearSurface(g,token);float s=GuiScale.Dpi(DeviceDpi)/96f;
            if(!Wrap){GuiTheme.Label(g,Text,Px,Ink,ClientRectangle,GuiScale.Dpi(DeviceDpi));return;}
            var lines=Lines(Text,Px,Width/s);
            for(int i=0;i<lines.Count;i++)GuiTheme.Label(g,lines[i],Px,Ink,new RectangleF(0,i*LineHeight*s,Width,LineHeight*s),GuiScale.Dpi(DeviceDpi));
        });
    }

    /// <summary>A number field in the app's glass style: − and + buttons (hold to repeat) or typing. The wheel is left to page scrolling.</summary>
    internal sealed class Stepper : Control
    {
        readonly Pill minus=new("−"){Modern=true,GuiBackColor=GuiTheme.Surface},plus=new("+"){Modern=true,GuiBackColor=GuiTheme.Surface};
        readonly Field field=new(""){Modern=true,GuiBackColor=GuiTheme.Surface};
        readonly System.Windows.Forms.Timer repeat=new();
        readonly decimal min,max,step;readonly int decimals;decimal current;int direction;
        public event Action ValueChanged;
        public Stepper(int min,int max,int decimals)
        {
            this.min=min;this.max=max;this.decimals=decimals;step=decimals>0?.5m:1;current=min;
            field.Box.TextAlign=HorizontalAlignment.Center;Controls.AddRange(new Control[]{minus,field,plus});
            foreach(var (b,d) in new[]{(minus,-1),(plus,1)}){
                b.MouseDown+=(_,e)=>{if(e.Button!=MouseButtons.Left)return;direction=d;Nudge();repeat.Interval=420;repeat.Start();};
                b.MouseUp+=(_,_)=>repeat.Stop();b.MouseLeave+=(_,_)=>repeat.Stop();
            }
            repeat.Tick+=(_,_)=>{repeat.Interval=55;Nudge();};
            field.Box.KeyDown+=(_,e)=>{
                if(e.KeyCode==Keys.Enter){Commit();e.SuppressKeyPress=true;}
                else if(e.KeyCode==Keys.Escape){ShowValue();e.SuppressKeyPress=true;}
                else if(e.KeyCode is Keys.Up or Keys.Down){Value=current+(e.KeyCode==Keys.Up?step:-step);e.SuppressKeyPress=true;}
            };
            field.Box.Leave+=(_,_)=>Commit();
            ShowValue();
        }
        void Nudge()=>Value=current+direction*step;
        void Commit(){if(decimal.TryParse(field.Box.Text.Trim().TrimEnd('%'),out var typed))Value=typed;else ShowValue();}
        void ShowValue()=>field.Box.Text=current.ToString(decimals>0?"0.0":"0");
        public decimal Value
        {
            get=>current;
            set{var next=Math.Clamp(Math.Round(value,decimals),min,max);if(next==current){ShowValue();return;}current=next;ShowValue();ValueChanged?.Invoke();}
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            int h=Height,gap=(int)(6*GuiScale.Dpi(DeviceDpi)/96f);
            minus.SetBounds(0,0,h,h);plus.SetBounds(Width-h,0,h,h);field.SetBounds(h+gap,0,Math.Max(10,Width-2*h-2*gap),h);base.OnLayout(e);
        }
        protected override void OnPaintBackground(PaintEventArgs e)=>GuiRaster.WithSurface(e.Graphics,this,GuiTheme.Surface,g=>GuiRaster.ClearSurface(g,GuiTheme.Surface));
        protected override void Dispose(bool disposing){if(disposing)repeat.Dispose();base.Dispose(disposing);}
    }

    /// <summary>Rows with their own checkbox. Clicking the box toggles it; clicking the text only selects the row.</summary>
    internal sealed class CheckList : ListBox
    {
        readonly float s;readonly List<bool> checks=new();int hover=-1;
        public event Action<int,bool> Toggled;
        [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd,string app,string list);
        public CheckList(float s)
        {
            this.s=s;DrawMode=DrawMode.OwnerDrawFixed;ItemHeight=(int)(30*s);BorderStyle=BorderStyle.None;IntegralHeight=false;
            BackColor=GuiTheme.Field;ForeColor=GuiTheme.Text;SetStyle(ControlStyles.OptimizedDoubleBuffer,true);
        }
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);SetWindowTheme(Handle,"DarkMode_Explorer",null);}
        public void Add(string text,bool on){Items.Add(text);checks.Add(on);}
        public void Clear(){Items.Clear();checks.Clear();hover=-1;}
        public bool GetItemChecked(int i)=>checks[i];
        public void SetItemChecked(int i,bool on){if(checks[i]==on)return;checks[i]=on;Invalidate(GetItemRectangle(i));Toggled?.Invoke(i,on);}
        Rectangle Box(Rectangle row){int size=(int)(16*s);return new Rectangle(row.X+(int)(12*s),row.Y+(row.Height-size)/2,size,size);}
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int i=IndexFromPoint(e.Location);
            if(e.Button==MouseButtons.Left&&i>=0&&i<checks.Count){
                var box=Box(GetItemRectangle(i));box.Inflate((int)(8*s),(int)(6*s));
                if(box.Contains(e.Location)){SetItemChecked(i,!checks[i]);return;}
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e){int i=IndexFromPoint(e.Location);if(i!=hover){hover=i;Invalidate();}base.OnMouseMove(e);}
        protected override void OnMouseLeave(EventArgs e){hover=-1;Invalidate();base.OnMouseLeave(e);}
        protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Space&&SelectedIndex>=0){SetItemChecked(SelectedIndex,!checks[SelectedIndex]);e.Handled=true;return;}base.OnKeyDown(e);}
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if(e.Index<0||e.Index>=Items.Count){using var empty=new SolidBrush(GuiTheme.Field);e.Graphics.FillRectangle(empty,e.Bounds);return;}
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;bool selected=(e.State&DrawItemState.Selected)!=0,on=checks[e.Index];
            using(var bg=new SolidBrush(selected?GuiTheme.Selected:e.Index==hover?GuiTheme.Hover:GuiTheme.Field))g.FillRectangle(bg,e.Bounds);
            if(selected){using var bar=new SolidBrush(GuiTheme.Accent);g.FillRectangle(bar,e.Bounds.X,e.Bounds.Y+(int)(6*s),(int)(3*s),e.Bounds.Height-(int)(12*s));}
            var box=Box(e.Bounds);
            using(var path=Round(box,4*s)){
                if(on){using var fill=new SolidBrush(GuiTheme.Accent);g.FillPath(fill,path);
                    using var tick=new Pen(GuiTheme.Bg,2*s){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
                    g.DrawLines(tick,new[]{new PointF(box.X+box.Width*.24f,box.Y+box.Height*.52f),new PointF(box.X+box.Width*.43f,box.Y+box.Height*.7f),new PointF(box.X+box.Width*.77f,box.Y+box.Height*.32f)});}
                else{using var rim=new Pen(Color.FromArgb(120,GuiTheme.Dim),1.4f*s);g.DrawPath(rim,path);}
            }
            var text=new Rectangle(box.Right+(int)(12*s),e.Bounds.Y,e.Bounds.Width-box.Right-(int)(20*s),e.Bounds.Height);
            TextRenderer.DrawText(g,Items[e.Index].ToString(),Font,text,selected?GuiTheme.Accent:on?GuiTheme.Text:GuiTheme.Dim,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        }
        static GraphicsPath Round(RectangleF r,float radius)
        {
            var p=new GraphicsPath();float d=radius*2;
            p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
        }
    }
}
