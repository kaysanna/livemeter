using System.Drawing.Drawing2D;
namespace LiveMeter;
sealed partial class MainForm
{
    enum AppView { Damage, Buffs, Clone, Battles, Report, Ctl, Loadout }
    static readonly AppView[] NavigationViews={AppView.Damage,AppView.Buffs,AppView.Battles,AppView.Report,AppView.Clone,AppView.Ctl,AppView.Loadout};
    LoadoutPanel loadout;
    readonly CloneInventoryPanel cloneInventory=new();
    AppView View => (AppView)tabs.Selected;
    readonly GuiNavigation navigation=new();readonly GuiSummary guiSummary=new();readonly GuiDamage guiDamage=new();
    readonly GuiSidebarAnimation sidebarAnimation=new();
    readonly Pill overviewButton=new("Overview  /  Details"),detailsButton=new("Details"),battleOpen=new("Open report");
    readonly GuiWindowButton guiMinimize=new("—"),guiMaximize=new("□"),guiClose=new("×");
    bool changingGuiChrome;
    readonly Pill ctlPrimary=new("Apply · level 60"){Primary=true};
    readonly Field battleSearch=new("Search by team or enemy");
    readonly GuiSwitch pinSwitch=new("Pin on top"),overlaySwitch=new("Buff Overlay"),overlayV2Switch=new("Overlay V2");
    readonly Pill overlaySettings=new("Overlay settings"){GuiBackColor=GuiTheme.Sidebar};
    void ShowOverlaySettings(){OverlayWindowState.PlaceUnpositioned(overlayPreferences,Screen.FromControl(this).Bounds);using var pane=new OverlaySettingsPane(overlayPreferences,()=>engine,GuiScale.Dpi(DeviceDpi)/96f);pane.ShowDialog(this);}
    readonly GuiScrollHost ctlViewport=new(){BorderStyle=BorderStyle.None};
    readonly Pill checkUpdates=new("Check for updates"){Enabled=false};
    readonly Pill restartUpdate=new("Restart now to apply"){GuiPlain=true,GuiPlainSize=11,GuiPlainColor=GuiTheme.Accent,Visible=false};
    bool updateReady;
    string updateStatus="";
    static string UpdateButtonLabel(string text,bool busy,bool ready)
    {
        if(ready)return "Restart To Apply";
        if(text.StartsWith("Downloading",StringComparison.Ordinal)) {
            int separator=text.LastIndexOf('—');
            return separator>=0&&text.EndsWith('%')?"Downloading "+text[(separator+1)..].Trim():"Downloading…";
        }
        if(text.StartsWith("Verifying",StringComparison.Ordinal))return "Verifying…";
        if(text.StartsWith("Installing",StringComparison.Ordinal))return "Installing…";
        return busy?"Checking…":"Check for updates";
    }
    internal void BindUpdates(BackgroundUpdate updates)
    {
        checkUpdates.Enabled=true;
        checkUpdates.Click+=async(_,_)=>{
            if(updates.IsReady){updates.InstallAndRestart();return;}
            await updates.CheckNowAsync();
        };
        restartUpdate.Click+=(_,_)=>updates.InstallAndRestart();
        updates.StatusChanged+=(text,busy)=>{
            bool ready=updates.IsReady;
            if(IsDisposed||Disposing||!IsHandleCreated)return;
            try{BeginInvoke((Action)(()=>{
                if(IsDisposed||Disposing)return;
                updateStatus=text;checkUpdates.Enabled=!busy;
                updateReady=ready;restartUpdate.Visible=ready;
                checkUpdates.Text=UpdateButtonLabel(text,busy,ready);checkUpdates.Primary=ready;
                checkUpdates.AccessibleName=ready?"Install downloaded update and restart LiveMeter":checkUpdates.Text;
                checkUpdates.AccessibleDescription=text;
                checkUpdates.Invalidate();footer.Invalidate();
            }));}catch(InvalidOperationException){}
        };
    }
    BattleInfo selectedBattle;
    // Keep one desktop layout while resizing.
    bool WideGui => true;
    Size GuiMinimumClient => new Size(1440,980);
    void UpdateMinimumSize(){float k=GuiScale.Dpi(DeviceDpi)/96f;var m=GuiMinimumClient;var size=new Size((int)Math.Round(m.Width*k),(int)Math.Round(m.Height*k));MinimumSize=size;}
    bool showDamageDetails,guiReady,guiModalOpen;
    public void SetGuiModalOpen(bool value){guiModalOpen=value;LayoutAll();Invalidate(true);}
    void InitializeGui(){
        Controls.Add(sidebarAnimation);Controls.Add(cloneInventory);
        loadout=new LoadoutPanel(ctl);Controls.Add(loadout);
        Controls.Add(overlaySettings);GuiTheme.Apply(overlaySettings);overlaySettings.Click+=(_,_)=>ShowOverlaySettings();
        footer.Controls.Add(restartUpdate);GuiTheme.Apply(restartUpdate);restartUpdate.AccessibleName="Install downloaded update and restart LiveMeter";
        Controls.Add(checkUpdates);GuiTheme.Apply(checkUpdates);checkUpdates.AccessibleName="Check for updates";
        foreach(Control c in new Control[]{navigation,guiSummary,guiDamage,overviewButton,detailsButton,battleSearch,battleOpen,ctlPrimary,guiMinimize,guiMaximize,guiClose,pinSwitch,overlaySwitch,overlayV2Switch,ctlViewport})Controls.Add(c);
        ctl.Parent=ctlViewport;GuiTheme.Apply(ctl);foreach(var v in views)GuiTheme.Apply(v);
        foreach(var c in new Control[]{filter,allBuffs,overviewButton,detailsButton,battleSearch,battleOpen,ctlPrimary})GuiTheme.Apply(c);overviewButton.GuiPlain=true;overviewButton.GuiPlainSize=16;overviewButton.GuiPlainBold=true;overviewButton.GuiPlainColor=GuiTheme.Accent;overviewButton.GuiPointY=11;
        guiMinimize.Click+=(_,_)=>WindowState=FormWindowState.Minimized;guiMaximize.Click+=(_,_)=>{MaximizedBounds=Screen.FromControl(this).WorkingArea;WindowState=WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized;};guiClose.Click+=(_,_)=>Close();
        navigation.Changed+=i=>tabs.Selected=(int)NavigationViews[i];
        overviewButton.Click+=(_,_)=>{showDamageDetails=!showDamageDetails;LayoutAll();};detailsButton.Click+=(_,_)=>{showDamageDetails=true;LayoutAll();};
        guiDamage.Details+=()=>{showDamageDetails=true;LayoutAll();};guiDamage.ChooseFolder+=PickFolder;
        pinSwitch.Toggled+=()=>{TopMost=!TopMost;LayoutAll();};overlaySwitch.Toggled+=()=>{ToggleOverlay();LayoutAll();};overlayV2Switch.Toggled+=()=>{ToggleOverlayV2();LayoutAll();};
        ctlPrimary.Click+=(_,_)=>ctl.InvokeGuiPrimary();
        battleSearch.Box.TextChanged+=(_,_)=>Refresh2();battleOpen.Primary=true;battleOpen.Click+=(_,_)=>{if(selectedBattle!=null)OpenBattle(selectedBattle);};
        ctl.LayoutExtentChanged+=()=>{if(guiReady&&View==AppView.Ctl)LayoutAll();};ctlViewport.MouseEnter+=(_,_)=>ctlViewport.Focus();guiReady=true;
        ConfigureGuiTables();
    }
    static string GuiNumber(double value)=>N(value).Replace('k','K');
    static string GuiClock(double seconds,bool tenths=false)=>tenths?$"{(int)seconds/60:00}:{seconds%60:00.0}":$"{(int)seconds/60:00}:{(int)seconds%60:00}";
    static string GuiSkillLabel(string raw){
        if(raw=="Player_ElementAbnormalBuff")return "Anomaly Damage";
        var alias=OverlayCatalog.AnimatorAliases.Keys.Where(a=>raw.StartsWith(a+"_",StringComparison.Ordinal)).OrderByDescending(a=>a.Length).FirstOrDefault();
        var suffix=alias!=null?raw[(alias.Length+1)..]:raw;
        return suffix switch{"Normal"=>"Basic Attack","ExSp"=>"EX Special Attack","Sp"=>"Special Attack","QTE"=>"Chain Attack","ExQTE"=>"Ultimate",_=>System.Text.RegularExpressions.Regex.Replace(suffix.Replace('_',' '),@"(?<=[a-z0-9])(?=[A-Z])"," ")};
    }
    void ConfigureGuiTables(){
        buffs.BoldFirst=skills.BoldFirst=true;filter.Box.PlaceholderText="Search buffs or characters";
        damage.GuiColumns=new[]{170,130,90,130,140,95,80,120,130};damage.GuiRowHeight=82;
        buffs.GuiColumns=new[]{310,230,150,120,130,160};buffs.GuiRowHeight=64;
        skills.GuiColumns=new[]{360,240,190,190,130};skills.GuiRowHeight=64;
        battles.GuiColumns=new[]{115,145,285,100,100,120,110,135};battles.GuiRowHeight=64;
    }
    void LayoutAll(){
        if(!guiReady||changingGuiChrome)return;
        UpdateMinimumSize();
        {
            float scale=GuiScale.Dpi(DeviceDpi)/96f;var minimum=GuiMinimumClient;
            var required=new Size(Math.Max(ClientSize.Width,(int)Math.Round(minimum.Width*scale)),Math.Max(ClientSize.Height,(int)Math.Round(minimum.Height*scale)));
            if(ClientSize!=required){changingGuiChrome=true;try{ClientSize=required;}finally{changingGuiChrome=false;}}
        }
        var chrome=FormBorderStyle.None;
        if(FormBorderStyle!=chrome){changingGuiChrome=true;try{var size=ClientSize;MinimumSize=Size.Empty;FormBorderStyle=chrome;float k=GuiScale.Dpi(DeviceDpi)/96f;UpdateMinimumSize();ClientSize=size;}finally{changingGuiChrome=false;}}
        foreach(var p in new[]{reset,folder,pin,overlayBtn,overlayV2Btn,backToLive})p.Modern=true;footer.Modern=true;
        filter.Visible=allBuffs.Visible=false;
        foreach(var c in new Control[]{navigation,guiSummary,guiDamage,overviewButton,detailsButton,battleSearch,battleOpen,ctlPrimary,guiMinimize,guiMaximize,guiClose,pinSwitch,overlaySwitch,overlayV2Switch,ctlViewport})c.Visible=false;
        foreach(var v in views)v.Visible=false;
        Text="LiveMeter";tabs.Visible=hero.Visible=report.Visible=false;LayoutGui();Invalidate();
    }
    void LayoutGui(){
        float s=GuiScale.Dpi(DeviceDpi)/96f;int P(float v)=>(int)Math.Round(v*s);bool wide=WideGui,onCtl=View==AppView.Ctl;
        int left=wide?258:12;
        int width=ClientSize.Width-P(left)-P(wide?36:12),right=ClientSize.Width-P(wide?36:12);
        void B(Control c,float x,float y,float ww,float hh){c.SetBounds(P(x),P(y),P(ww),P(hh));c.Visible=true;}
        float logicalW=ClientSize.Width/s,logicalH=ClientSize.Height/s,contentW=width/s;
        if(wide)B(checkUpdates,25,logicalH-52,174,32);
        if(wide){B(guiMinimize,logicalW-178,20,30,28);B(guiMaximize,logicalW-142,20,30,28);B(guiClose,logicalW-106,20,30,28);}else{guiMinimize.Visible=guiMaximize.Visible=guiClose.Visible=false;}
        navigation.Vertical=wide;B(navigation,wide?0:12,wide?118:(View==AppView.Damage?54:45),wide?224:logicalW-12,wide?49*NavigationViews.Length:(View==AppView.Damage?33:30));
        sidebarAnimation.Visible=wide;
        if(wide)B(sidebarAnimation,72,457,80,46);
        folder.Text="Logs folder";folder.Visible=wide;if(wide)B(folder,logicalW-206,61,168,38);
        foreach(var c in new[]{pin,overlayBtn,overlayV2Btn})c.Visible=false;
        reset.Visible=wide;reset.Text=wide?"Reset live data":"Reset data";reset.GuiBackColor=checkUpdates.GuiBackColor=wide?GuiTheme.Sidebar:GuiTheme.Bg;if(wide)B(reset,25,735,174,38);
        pinSwitch.Checked=TopMost;overlaySwitch.Checked=overlay!=null;overlayV2Switch.Checked=overlayV2!=null;
        overlaySettings.Visible=wide;
        if(wide){B(pinSwitch,25,559,174,32);B(overlaySwitch,25,604,174,32);B(overlayV2Switch,25,649,174,32);B(overlaySettings,25,693,174,32);}
        battleOpen.GuiBackColor=wide?GuiTheme.Surface:GuiTheme.Bg;battles.GuiAutoHideScrollbars=!wide;bool historical=viewing!=null||loadingView;backToLive.Visible=wide&&historical;
        backToLive.Primary=true;if(backToLive.Visible)B(backToLive,logicalW-420,61,194,38);
        footer.Visible=wide;if(wide)B(footer,left,logicalH-44,contentW,44);
        restartUpdate.SetBounds(Math.Max(0,footer.Width-P(185)),P(6),P(180),P(32));restartUpdate.Visible=wide&&updateReady;
        cloneInventory.Visible=false;
        loadout.Visible=!guiModalOpen&&View==AppView.Loadout;
        if(guiModalOpen)return;
        if(View==AppView.Loadout){B(loadout,left,142,contentW,Math.Max(100,logicalH-196));return;}
        if(View==AppView.Clone){B(cloneInventory,left,142,contentW,Math.Max(100,logicalH-196));return;}
        if(View==AppView.Report){
            B(hero,left,142,contentW,104);
            B(report,left,260,contentW,Math.Max(40,logicalH-320));
            if(backToLive.Visible)B(backToLive,logicalW-420,61,194,38);
            ctl.Visible=false;return;
        }
        if(onCtl){ctl.CompactGui=!wide;ctlViewport.Visible=true;B(ctlViewport,wide?258:12,wide?136:120,wide?contentW:logicalW-12,wide?Math.Max(100,logicalH-196):logicalH-176);if(!wide){ctlPrimary.GuiBackColor=ctl.GuiTitle=="Disc workshop"?GuiTheme.Sidebar:GuiTheme.Bg;ctlPrimary.Text=ctl.GuiPrimaryText;B(ctlPrimary,14,logicalH-(ctl.GuiTitle=="Agent mindscapes"?53:52),logicalW-28,38);}
            ctlViewport.SetContent(ctl,P(ctl.MinimumLayoutWidth),P(ctl.MinimumLayoutHeight),wide?0:P(10));ctl.Visible=true;return;}
        ctl.Visible=false;bool empty=View==AppView.Damage&&guiDamage.Empty;
        if(View!=AppView.Battles&&!empty){guiSummary.Compact=!wide;B(guiSummary,left,wide?142:102,contentW,wide?115:86);}
        if(View==AppView.Damage){
            if(empty){guiSummary.Visible=false;B(guiDamage,left,wide?153:102,contentW,wide?logicalH-250:logicalH-138);}
            else if(showDamageDetails){B(damage,left,wide?336:198,contentW,wide?290:logicalH-260);B(overviewButton,left+20,wide?696:logicalH-62,200,38);}
            else{guiDamage.Compact=!wide;B(guiDamage,left,wide?282:208,contentW,wide?633:137);if(!wide){B(detailsButton,14,345,100,38);B(reset,127,345,120,38);}}
        }else if(View==AppView.Buffs){B(filter,left,wide?309:198,wide?450:contentW-210,42);B(allBuffs,wide?logicalW-340:logicalW-212,wide?310:198,wide?304:200,38);allBuffs.Text="All holders + system buffs";B(buffs,left,wide?384:250,contentW,wide?300:logicalH-300);}
        else {
            battles.GuiRowHeight=64;battles.GuiColumns=new[]{160,145,275,240,80,110,90,135};
            battles.GuiCellColumns=null;battles.GuiHeaders=null;battles.GuiHorizontalScroll=false;
            battles.GuiExpandColumns=true;battles.GuiTeamColumn=2;battles.GuiWrapColumn=3;
            battleSearch.Box.PlaceholderText="Search by team or enemy";
            B(battleSearch,left,170,440,42);
            B(battles,left,235,contentW,Math.Max(100,logicalH-295));
        }
    }
    void ShowDisplayOptions(){var menu=new ContextMenuStrip{BackColor=GuiTheme.Surface,ForeColor=GuiTheme.Text,Renderer=new GuiMenuRenderer()};menu.Items.Add("Minimize window",null,(_,_)=>WindowState=FormWindowState.Minimized);menu.Items.Add("Maximize or restore",null,(_,_)=>guiMaximize.PerformGuiClick());menu.Items.Add("Close window",null,(_,_)=>Close());menu.Items.Add(new ToolStripSeparator());menu.Items.Add("Logs folder…",null,(_,_)=>PickFolder());if(viewing!=null||loadingView)menu.Items.Add("Back to live",null,(_,_)=>backToLive.InvokeClick());menu.Items.Add("Pin on top",null,(_,_)=>{TopMost=!TopMost;LayoutAll();});menu.Items.Add("Toggle Overlay",null,(_,_)=>{ToggleOverlay();LayoutAll();});menu.Items.Add("Toggle Overlay V2",null,(_,_)=>{ToggleOverlayV2();LayoutAll();});menu.Closed+=(_,_)=>menu.Dispose();menu.Show(this,new Point(Math.Max(0,ClientSize.Width-260),Math.Max(0,ClientSize.Height-50)));}
    RectangleF GuiBrandBounds { get { float s=GuiScale.Dpi(DeviceDpi)/96f;return WideGui?new RectangleF(18*s,20*s,190*s,48*s):new RectangleF(12*s,8*s,150*s,34*s); } }
    void ShowAbout(){using var about=new AboutWindow();about.ShowDialog(this);}
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData){if(keyData==Keys.F1){ShowAbout();return true;}return base.ProcessCmdKey(ref msg,keyData);}
    protected override void OnMouseClick(MouseEventArgs e){base.OnMouseClick(e);if(e.Button==MouseButtons.Left&&GuiBrandBounds.Contains(e.Location)){ShowAbout();return;}if(View==AppView.Report||WideGui||e.Button!=MouseButtons.Left)return;float s=GuiScale.Dpi(DeviceDpi)/96f;if(e.Y<42*s&&e.X>ClientSize.Width-170*s){ShowDisplayOptions();return;}if(e.Y>380*s){if(e.X>430*s)PickFolder();else if(e.X>300*s)ShowDisplayOptions();}}
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool ReleaseCapture();
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left&&!GuiBrandBounds.Contains(e.Location)&&e.Y<48*GuiScale.Dpi(DeviceDpi)/96f&&(WideGui||e.X<ClientSize.Width-170*GuiScale.Dpi(DeviceDpi)/96f)){ReleaseCapture();SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);}}
    protected override void WndProc(ref Message m){base.WndProc(ref m);if(!guiReady||m.Msg!=0x84||WindowState!=FormWindowState.Normal)return;long v=(long)m.LParam;var p=PointToClient(new Point((short)v,(short)(v>>16)));int edge=(int)(6*GuiScale.Dpi(DeviceDpi)/96f);bool l=p.X<edge,r=p.X>=ClientSize.Width-edge,t=p.Y<edge,b=p.Y>=ClientSize.Height-edge;if(l||r||t||b)m.Result=(IntPtr)(t?(l?13:r?14:12):b?(l?16:r?17:15):l?10:11);}
    void PaintGuiBackground(Graphics g){
        GuiRaster.ClearSurface(g,GuiTheme.Bg);float s=GuiScale.Dpi(DeviceDpi)/96f,w=ClientSize.Width/s,h=ClientSize.Height/s;bool wide=WideGui;float left=wide?258:14,cw=w-left-(wide?36:14);
        RectangleF R(float x,float y,float ww,float hh)=>new(x*s,y*s,ww*s,hh*s);
        void T(float x,float y,float ww,float hh,string text,float px,Color color,bool bold=false,bool center=false)=>GuiTheme.Label(g,text,px,color,R(x,y,ww,hh),GuiScale.Dpi(DeviceDpi),bold,center);
        void P(float x,float y,string text,float px,Color color,bool bold=false)=>GuiTheme.PointText(g,text,px,color,new(x*s,y*s),GuiScale.Dpi(DeviceDpi),bold);
        g.SmoothingMode=SmoothingMode.AntiAlias;using var edge=new Pen(GuiTheme.Border,s);
        if(wide){GuiTheme.Fill(g,R(0,0,224,h),0,GuiTheme.Sidebar);GuiLines.Draw(g,new[]{(224d,0d),(224d,(double)h)},GuiTheme.Hairline);
            GuiBrand.Draw(g,R(24,26,34,34));P(70,28,"KaysanMeter",20,GuiTheme.Text,true);P(25,90,"COMBAT WORKSPACE",10,GuiTheme.Dim,true);
            GuiLines.Draw(g,new[]{(22d,508d),(202d,508d)},GuiTheme.Hairline);P(25,532,"DISPLAY",10,GuiTheme.Dim,true);
            GuiTheme.Card(g,R(18,h-180,188,88),GuiTheme.Status,10*s,true);P(32,h-166,feedPath.Length>0?"●  Logger connected":"Waiting for logs",13,feedPath.Length>0?GuiTheme.Good:GuiTheme.Dim,true);P(32,h-141,"Watching combat logs",12,GuiTheme.Dim);
            P(25,h-76,$"LiveMeter v{AppUpdate.Current.ToString(3)}",11,GuiTheme.Dim);
            P(258,24,"WORKSPACE  /  "+(View==AppView.Ctl?"CONTROLS":GuiNavigation.Names[Array.IndexOf(NavigationViews,View)].ToUpperInvariant()),11,GuiTheme.Dim,true);
            if(viewing!=null){GuiTheme.Card(g,R(w-298,66,78,28),GuiTheme.Chip,14*s,false);T(w-298,66,78,28,"HISTORY",12,GuiTheme.Accent,true,true);}
        }else{GuiTheme.PointText(g,"LiveMeter",View==AppView.Damage?21:20,GuiTheme.Text,new((View==AppView.Damage?16:14)*s,(View==AppView.Damage?13:9)*s),GuiScale.Dpi(DeviceDpi),true);}

        string title=guiModalOpen?"Connect HoYoLAB":View switch{AppView.Damage=>guiDamage.Empty?"Ready when you are":showDamageDetails?"Damage / detailed metrics":"Damage overview",AppView.Buffs=>"Buff uptime",AppView.Loadout=>"Loadout",AppView.Clone=>"Clone Live Inv",AppView.Battles=>"Battle library",AppView.Ctl=>ctl.GuiTitle,_=>"Report"};
        string desc=guiModalOpen?"Import your discs into the workshop.":View switch{AppView.Damage=>guiDamage.Empty?"Connect your log folder and start a battle.":showDamageDetails?"All existing character metrics, in one readable table.":"Follow the team. Understand every contribution.",AppView.Buffs=>"See what stayed active—and what dropped.",AppView.Loadout=>"Review a team build and equip the selected player’s agents.",AppView.Clone=>"Convert a live-account ZOD export into a server inventory save.",AppView.Battles=>"Pick an attempt and revisit the full story.",AppView.Report=>currentReport?.Unsettled==true?"Unsettled capture. Score, loadout and settlement details are unavailable.":"Original battle details, charts and statistics.",_=>"Manage the selected player from one workspace."};
        if(wide){P(left,53,title,30,GuiTheme.Text,true);P(left,96,desc,14,GuiTheme.Dim);}else if(View!=AppView.Damage)GuiTheme.PointText(g,title,20,GuiTheme.Text,new(left*s,85*s),GuiScale.Dpi(DeviceDpi),true);
        if(View==AppView.Buffs&&wide){T(left,285,450,18,"FILTER",12,GuiTheme.Dim);P(left+20,734,"Read uptime at a glance",19,GuiTheme.Text,true);P(left+20,772,"Detailed holder and system-buff data stays one filter away.",14,GuiTheme.Dim);}
        if(View==AppView.Damage&&showDamageDetails&&wide){P(left,290,"Character details",20,GuiTheme.Text,true);P(left+20,750,"A compact detail view preserves crit, hit, daze and anomaly values.",14,GuiTheme.Dim);}
        if(View==AppView.Battles)T(left,146,440,18,"FIND A BATTLE",12,GuiTheme.Dim);
        if(!wide&&View==AppView.Ctl&&ctl.GuiSingleDisc)GuiRaster.Label(g,"Scroll for substats ↓",11,GuiTheme.Dim,R(338,85,w-352,27),GuiScale.Dpi(DeviceDpi),false,false,true);
        if(!wide&&View==AppView.Ctl&&ctl.GuiTitle=="Disc workshop")GuiTheme.Fill(g,R(0,h-56,w,56),0,GuiTheme.Sidebar);
        if(!wide&&View==AppView.Battles)GuiTheme.PointText(g,"Horizontal scroll reveals enemy, score and team DPS →",11,GuiTheme.Dim,new(14*s,349*s),GuiScale.Dpi(DeviceDpi));
        if(!wide&&View==AppView.Damage){GuiTheme.PointText(g,$"{guiDamage.Duration:0}s  ·  Connected",12,GuiTheme.Good,new(14*s,389*s),GuiScale.Dpi(DeviceDpi));GuiTheme.PointText(g,"Display options  ·  Logs folder",12,GuiTheme.Dim,new(319*s,389*s),GuiScale.Dpi(DeviceDpi));}
    }
}
