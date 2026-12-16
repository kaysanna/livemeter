namespace LiveMeter;
sealed partial class CtlTab
{
    public bool GuiSingleDisc=>page==2&&discMode.Selected==0;
    public bool CompactGui;int guiScrollOffset;readonly Panel conceptBody=new(){BackColor=GuiTheme.Bg};
    public void SetGuiScrollOffset(int value){if(guiScrollOffset==value)return;guiScrollOffset=value;LayoutConcept();}
    public string GuiPrimaryText=>page switch{0=>"Apply · level 60",1=>"Give W-Engine",2=>discMode.Selected==0?"Make disc":discMode.Selected==1?"Make all 6 discs":correcting?"Save correction":"Make these discs",4=>"Apply Potential",5=>"Unlock agent",_=>"Set entrance"};
    public void InvokeGuiPrimary(){(page switch{0=>applyMind,1=>giveWeapon,2=>discMode.Selected==0?makeDisc:discMode.Selected==1?makeSet:correcting?saveCorrection:scanMake,4=>applyPotential,5=>applyUnlock,_=>setHadal}).InvokeClick();}
    readonly List<Control> conceptControls=new();readonly List<(string text,float x,float y,float w)> conceptLabels=new();
    readonly List<RectangleF> conceptCards=new();
    readonly Choice mindValue=new(),levelValue=new(),phaseValue=new(),setValue=new(),slotValue=new(),discLevelValue=new(),fullLevelValue=new(),slotLevelValue=new(),editLevelValue=new(),compactAgent=new(),compactWeapon=new();
    readonly Choice[] rollValues=Enumerable.Range(0,4).Select(_=>new Choice()).ToArray(),editRollValues=Enumerable.Range(0,4).Select(_=>new Choice()).ToArray();
    readonly Table conceptPlan=new(new Col("DISC",0,true),new Col("MAIN STAT",320,true),new Col("SUBSTAT PLAN (TOTAL ROLLS)",590,true));
    readonly Table conceptScan=new(new Col("DISCS READ",0,true),new Col("MAIN STAT",300,true),new Col("STATUS",180,true)){Clickable=true};
    readonly Pill saveCorrection=new("Save correction"),cancelCorrection=new("Cancel");
    bool conceptReady,syncConcept,correcting;ScannedDisc correctionBefore;
    void InitializeConceptControls(){
        Controls.Add(conceptBody);conceptBody.Paint+=(_,e)=>GuiRaster.WithSurface(e.Graphics,conceptBody,GuiTheme.Bg,PaintCompactBody);
        foreach(var c in new Control[]{mindValue,levelValue,phaseValue,setValue,slotValue,discLevelValue,fullLevelValue,slotLevelValue,editLevelValue,compactAgent,compactWeapon,conceptPlan,conceptScan,saveCorrection,cancelCorrection}.Concat(rollValues).Concat(editRollValues)){Controls.Add(c);conceptControls.Add(c);}
        Choice Bind(Choice choice,Segment segment,IEnumerable<string> labels){choice.SetItems(labels);choice.Selected=choice.Items[segment.Selected];choice.Changed+=()=>{if(syncConcept)return;int i=choice.Items.IndexOf(choice.Selected);if(i>=0)segment.Selected=i;};segment.SelectedChanged+=(_,_)=>{syncConcept=true;choice.Selected=choice.Items[segment.Selected];syncConcept=false;};return choice;}
        Bind(mindValue,mind,Enumerable.Range(0,7).Select(i=>i.ToString()));Bind(levelValue,weaponLevel,new[]{"0","10","20","30","40","50","60"});Bind(phaseValue,phase,Enumerable.Range(1,5).Select(i=>"W"+i));Bind(slotValue,slot,Enumerable.Range(1,6).Select(i=>"Slot "+i));Bind(discLevelValue,discLevel,new[]{"5","10","15"});Bind(fullLevelValue,fullLevel,new[]{"5","10","15"});Bind(editLevelValue,edLevel,new[]{"5","10","15"});
        for(int i=0;i<4;i++){Bind(rollValues[i],subRolls[i],Enumerable.Range(0,7).Select(x=>x==1?"1 roll":x+" rolls"));Bind(editRollValues[i],edRolls[i],Enumerable.Range(0,7).Select(x=>x.ToString()));}
        slotLevelValue.SetItems(from i in Enumerable.Range(1,6) from l in new[]{5,10,15} select $"{i}  /  {l}");slotLevelValue.Selected="1  /  15";slotLevelValue.Changed+=()=>{if(syncConcept)return;var parts=slotLevelValue.Selected.Split('/');if(parts.Length==2&&int.TryParse(parts[0].Trim(),out var sl)&&int.TryParse(parts[1].Trim(),out var lv)){slot.Selected=sl-1;discLevel.Selected=Array.IndexOf(new[]{5,10,15},lv);}};
        void SyncSlotLevel(){syncConcept=true;slotLevelValue.Selected=$"{slot.Selected+1}  /  {new[]{5,10,15}[discLevel.Selected]}";syncConcept=false;}slot.SelectedChanged+=(_,_)=>SyncSlotLevel();discLevel.SelectedChanged+=(_,_)=>SyncSlotLevel();
        setValue.AllowCustom=set4.AllowCustom=set2.AllowCustom=true;set4.Changed+=()=>{if(int.TryParse(set4.Selected,out var custom)&&custom>0)set4Id.Box.Text=custom.ToString();};set2.Changed+=()=>{if(int.TryParse(set2.Selected,out var custom)&&custom>0)set2Id.Box.Text=custom.ToString();};setValue.SetItems(CtlData.Disks.Keys);setValue.Selected="";setValue.Placeholder="Choose a set";setValue.Changed+=()=>{if(syncConcept)return;if(CtlData.Disks.TryGetValue(setValue.Selected,out var id))setId.Box.Text=id.ToString();else if(int.TryParse(setValue.Selected,out id)&&id>0)setId.Box.Text=id.ToString();};
        compactAgent.AllowCustom=compactWeapon.AllowCustom=true;compactAgent.SetItems(CtlData.Avatars.Select(a=>$"{a.Key} · {a.Value}"));compactAgent.Selected="";compactAgent.Placeholder="Search agents or type an ID";compactAgent.Changed+=()=>{if(syncConcept)return;var name=compactAgent.Selected.Split(" · ")[0];if(CtlData.Avatars.TryGetValue(name,out var id))agentId.Box.Text=id.ToString();else if(int.TryParse(name,out id)&&id>0)agentId.Box.Text=id.ToString();};
        compactWeapon.SetItems(CtlData.Weapons.Select(a=>$"{a.Key} · {a.Value}"));compactWeapon.Selected="";compactWeapon.Placeholder="Search or type item ID";compactWeapon.Changed+=()=>{if(syncConcept)return;var name=compactWeapon.Selected.Split(" · ")[0];if(CtlData.Weapons.TryGetValue(name,out var id))weaponId.Box.Text=id.ToString();else if(int.TryParse(name,out id)&&id>0)weaponId.Box.Text=id.ToString();};
        conceptPlan.GuiColumns=new[]{200,320,590};conceptPlan.GuiRowHeight=30;conceptScan.GuiColumns=new[]{150,300,180};conceptScan.GuiRowHeight=42;
        conceptScan.RowClicked+=SelectScanned;
        saveCorrection.Primary=true;saveCorrection.Click+=(_,_)=>{EditChanged();correcting=false;LayoutAll();LayoutExtentChanged?.Invoke();};cancelCorrection.Click+=(_,_)=>{if(correctionBefore!=null&&scanSel>=0&&scanSel<scanned.Count)scanned[scanSel]=correctionBefore;correcting=false;RefreshScanTable();LayoutAll();LayoutExtentChanged?.Invoke();};
        setId.Box.PlaceholderText="Type any ID";agentSearch.Box.PlaceholderText=$"Search {CtlData.Avatars.Count} agents";weaponSearch.Box.PlaceholderText=$"Search {CtlData.Weapons.Count} W-Engines";conceptReady=true;
    }
    void BeginCorrection(){if(scanSel<0||scanSel>=scanned.Count)return;var d=scanned[scanSel];correctionBefore=new ScannedDisc{Slot=d.Slot,SetId=d.SetId,SetName=d.SetName,Level=d.Level,Main=d.Main,Subs=d.Subs.ToList(),Notes=d.Notes.ToList()};correcting=true;LayoutExtentChanged?.Invoke();}
    void RefreshConceptPlan(){if(!conceptReady)return;conceptPlan.SetRows(plan.Select((p,i)=>new Row{Bar=-1,Cells=new[]{"Slot "+(i+1),p.main,string.Join(" / ",p.subs.Select(s=>$"{s.stat} {s.rolls}"))}}).ToList());}
    void RefreshConceptScan(){if(!conceptReady)return;conceptScan.SetRows(scanned.Select((d,i)=>new Row{Bar=-1,Tag=i,Cells=new[]{"Slot "+d.Slot,d.Main,d.Ok&&d.Notes.Count==0?"Read":"Review"}}).ToList());}
    void LayoutConcept(){
        if(!conceptReady)return;conceptLabels.Clear();conceptCards.Clear();foreach(var list in pageControls)foreach(var c in list)c.Visible=false;foreach(var c in conceptControls)c.Visible=false;
        float dx=CompactGui?0:258,dy=CompactGui?0:136;
        void B(Control c,float x,float y,float w,float h){bool body=CompactGui&&y>=70;c.Parent=body?conceptBody:this;c.SetBounds(P(x-dx),P(y-dy-(body?70+guiScrollOffset:0)),P(w),P(h));c.Visible=true;}
        void L(string text,float x,float y,float w){conceptLabels.Add((text,x-dx,y-dy,w));}
        void Field(Control c,float x,float y,float w,string label){L(label,x,y,w);B(c,x,y+24,w,42);}
        void Card(float x,float y,float w,float h)=>conceptCards.Add(new(x-dx,y-dy,w,h));
        conceptBody.Visible=CompactGui;conceptBody.SetBounds(0,P(70),Width,Math.Max(P(20),Height-P(70)));status.CompactLabel=CompactGui;
        pages.GuiRadius=CompactGui?5:8;mind.GuiRadius=CompactGui?6:8;discMode.GuiRadius=CompactGui?5:8;discMode.GuiInactiveBorder=!CompactGui;pages.GuiUnselectedFill=CompactGui?GuiTheme.Sidebar:null;mind.GuiUnselectedFill=CompactGui?GuiTheme.Surface:GuiTheme.Control;discMode.GuiUnselectedFill=CompactGui?GuiTheme.Surface:GuiTheme.Control;pages.GuiItemWidth=CompactGui?90:145;B(pages,CompactGui?0:258,CompactGui?0:136,CompactGui?540:870,CompactGui?29:36);
        if(CompactGui){
            pages.GuiGap=5;pages.GuiTextSize=12;pages.GuiAllBold=false;pages.GuiSelectedBold=false;B(status,2,36,175,26);uidBox.GuiPlain=true;uidBox.GuiPointY=6;uidCap.GuiPointY=6;uidCap.GuiColor=GuiTheme.Text;uidCap.Text="UID";B(uidCap,187,36,22,28);B(uidBox,209,36,65,28);browse.GuiPlain=kick.GuiPlain=true;browse.GuiPointY=kick.GuiPointY=6;B(browse,360,36,39,28);B(kick,408,36,126,28);importLoadout.GuiPlain=true;importLoadout.GuiPointY=6;B(importLoadout,282,36,72,28);importLoadout.Text="Loadout";browse.Text="Folder";kick.Text="Kick player";log.Visible=false;
            if(page==0){Field(compactAgent,2,72,532,"AGENT");L("Mindscape",2,152,532);mind.GuiItemWidth=77;mind.GuiGap=8;mind.GuiTextSize=13;mind.GuiAllBold=true;mind.GuiPrimary=true;B(mind,2,180,539,36);applyMind.Text="Apply · level 60";}
            else if(page==1){Field(compactWeapon,2,73,532,"W-ENGINE");Field(levelValue,2,154,254,"LEVEL");Field(phaseValue,274,154,260,"OVERCLOCK");}
            else if(page==2){discMode.GuiItemWidth=180;discMode.GuiGap=8;discMode.GuiTextSize=12;discMode.GuiAllBold=false;discMode.GuiSelectedBold=false;B(discMode,2,70,540,29);if(discMode.Selected==0){Field(setValue,2,105,270,"DISC SET");Field(slotLevelValue,290,105,244,"SLOT / LEVEL");Field(mainStat,2,175,532,"MAIN STAT");for(int i=0;i<4;i++){Field(subStat[i],2,310+i*76,340,"STAT "+(i+1));Field(rollValues[i],358,310+i*76,176,"ROLLS");}}else if(discMode.Selected==1){preset.Prefix=set4.Prefix=set2.Prefix="";Field(preset,2,110,532,"PRESET");Field(set4,2,190,532,"4-PIECE SET");Field(set2,2,270,532,"2-PIECE SET");for(int i=0;i<3;i++){mains[i].Prefix="";Field(mains[i],2,350+i*80,532,"SLOT "+(i+4)+" MAIN STAT");}fullLevelValue.GuiPlain=false;Field(fullLevelValue,2,590,160,"LEVEL");B(conceptPlan,2,680,532,224);}else if(correcting){Field(edSet,2,110,532,"DISC SET");Field(edMain,2,190,532,"MAIN STAT");Field(editLevelValue,2,270,160,"LEVEL");for(int i=0;i<4;i++){Field(edSub[i],2,350+i*120,340,"SUBSTAT "+(i+1));Field(editRollValues[i],358,350+i*120,176,"ROLLS");}B(cancelCorrection,2,850,160,38);}else{B(scanOpen,2,110,164,38);B(scanPaste,184,110,164,38);B(scanHoyo,366,110,168,38);B(scanPic,2,176,532,260);B(conceptScan,2,470,532,296);}}
            else if(page==4){Field(compactAgent,2,72,532,"AGENT");Field(potentialLevel,2,154,260,"POTENTIAL");potential.GuiRadius=6;potential.GuiItemWidth=77;potential.GuiGap=8;potential.GuiTextSize=13;potential.GuiAllBold=true;potential.GuiPrimary=true;B(potential,2,234,539,36);B(potentialNote,2,286,532,30);}
            else if(page==5){Field(compactAgent,2,72,532,"AGENT");B(unlockNote,2,154,532,40);}
            else{B(hadalTable,2,75,532,150);Field(zoneBox,2,250,260,"ZONE ID");}
        }else{
            uidBox.GuiRadius=7;pages.GuiTextSize=14;pages.GuiSelectedBold=true;discMode.GuiSelectedBold=true;browse.GuiPlain=kick.GuiPlain=false;browse.GuiPointY=kick.GuiPointY=float.NaN;uidBox.GuiPlain=false;uidBox.GuiPointY=uidCap.GuiPointY=float.NaN;uidCap.GuiColor=null;browse.Text="Server folder";kick.Text="Kick player";Card(258,190,1146,66);B(status,278,204,169,38);uidCap.Text="Player UID";B(uidCap,467,204,77,38);B(uidBox,560,204,160,38);B(importLoadout,880,204,152,38);importLoadout.GuiPlain=false;importLoadout.GuiPointY=float.NaN;importLoadout.Text="Import loadout";B(browse,1045,204,145,38);B(kick,1203,204,180,38);B(log,258,Math.Max(824,136+Height/S-100),1146,100);
            LayoutDesktopBody(B,L,Field,Card);
        }
        foreach(Control c in Controls.Cast<Control>().Concat(conceptBody.Controls.Cast<Control>()))if(c is GlassControl gc){bool inside=conceptCards.Any(r=>new RectangleF(P(r.X),P(r.Y),P(r.Width),P(r.Height)).Contains(c.Left+c.Width/2,c.Top+c.Height/2));gc.GuiBackColor=inside?GuiTheme.Surface:GuiTheme.Bg;gc.Invalidate();}conceptBody.Invalidate();Invalidate();
    }
    void LayoutDesktopBody(Action<Control,float,float,float,float>B,Action<string,float,float,float>L,Action<Control,float,float,float,string>Field,Action<float,float,float,float>Card){
        float bodyBottom=Math.Max(794,Height/S+6);
        switch(page){
        case 4:
        case 5:
            L("AGENT LIBRARY",258,278,561);B(agentSearch,258,302,561,42);B(agentTable,258,366,561,bodyBottom-366);agentTable.GuiColumns=new[]{420,105};agentTable.GuiExpandColumns=true;agentTable.GuiRowHeight=65;agentTable.GuiIcons=false;agentTable.GuiAgentColumn=0;agentTable.GuiSelection=true;
            Card(843,302,561,bodyBottom-302);B(agentBadge,871,330,505,86);
            if(page==4){Field(potentialLevel,871,433,240,"POTENTIAL");Field(agentId,1137,433,239,"AGENT ID");L("Select a Potential level",871,543,505);potential.GuiTextSize=15;potential.GuiAllBold=true;potential.GuiItemWidth=513f/7;potential.GuiGap=8;potential.GuiPrimary=true;B(potential,871,582,505,48);B(potentialNote,871,650,505,28);B(applyPotential,871,bodyBottom-87,270,38);}
            else{Field(agentId,871,433,505,"AGENT ID");L("New agents start at level 1 and Mindscape 0.",871,543,505);B(unlockNote,871,582,505,28);B(applyUnlock,871,bodyBottom-87,270,38);}break;
        case 0:
            L("AGENT LIBRARY",258,278,561);B(agentSearch,258,302,561,42);B(agentTable,258,366,561,bodyBottom-366);agentTable.GuiColumns=new[]{420,105};agentTable.GuiExpandColumns=true;agentTable.GuiRowHeight=65;agentTable.GuiIcons=false;agentTable.GuiAgentColumn=0;agentTable.GuiSelection=true;
            Card(843,302,561,bodyBottom-302);B(agentBadge,871,330,505,86);Field(mindValue,871,433,240,"MINDSCAPE");Field(agentId,1137,433,239,"AGENT ID");L("Select a mindscape",871,543,505);mind.GuiTextSize=15;mind.GuiAllBold=true;mind.GuiItemWidth=513f/7;mind.GuiGap=8;mind.GuiPrimary=true;B(mind,871,582,505,48);B(applyMind,871,bodyBottom-87,270,38);applyMind.Text="Apply · level 60";break;
        case 1:
            L("W-ENGINES",258,278,561);B(weaponSearch,258,302,561,42);B(weaponTable,258,366,561,bodyBottom-366);weaponTable.GuiColumns=new[]{420,105};weaponTable.GuiExpandColumns=true;weaponTable.GuiRowHeight=64;weaponTable.GuiIcons=false;weaponTable.GuiWeaponColumn=0;weaponTable.GuiSelection=true;
            Card(843,302,561,bodyBottom-302);Field(weaponId,871,365,505,"W-ENGINE ID");Field(levelValue,871,462,240,"LEVEL");Field(phaseValue,1137,462,239,"OVERCLOCK / REFINEMENT");B(giveWeapon,871,bodyBottom-87,270,38);break;
        case 2:
            discMode.GuiTextSize=14;discMode.GuiAllBold=true;discMode.GuiItemWidth=154;discMode.GuiPrimary=true;discMode.GuiGap=12;B(discMode,258,280,462,38);
            if(correcting&&scanSel>=0&&discMode.Selected==2){
                edSet.Prefix=edMain.Prefix="";Card(258,286,1146,508);Field(edSet,286,374,500,"DISC SET");Field(edMain,822,374,552,"MAIN STAT");Field(editLevelValue,286,476,240,"LEVEL");
                for(int i=0;i<4;i++){Field(edSub[i],822,474+i*73,340,"SUBSTAT "+(i+1));Field(editRollValues[i],1188,474+i*73,186,"ROLLS");}B(saveCorrection,286,702,250,38);B(cancelCorrection,552,702,140,38);discMode.Visible=false;
            }else if(discMode.Selected==0){Field(setValue,278,344,420,"DISC SET");Field(setId,278,443,420,"SET ID");Field(slotValue,278,542,196,"SLOT");Field(discLevelValue,502,542,196,"LEVEL");Field(mainStat,278,641,420,"MAIN STAT");Card(740,344,664,418);
                for(int i=0;i<4;i++){Field(subStat[i],766,418+i*76,340,"STAT "+(i+1));Field(rollValues[i],1128,418+i*76,245,"ROLLS");}B(makeDisc,1132,778,272,38);
            }else if(discMode.Selected==1){
                preset.Prefix=set4.Prefix=set2.Prefix="";Field(preset,278,344,342,"PRESET");Field(set4,650,344,342,"4-PIECE SET");Field(set2,1022,344,342,"2-PIECE SET");
                for(int i=0;i<3;i++){mains[i].Prefix="";Field(mains[i],278+i*372,442,342,"SLOT "+(i+4)+" MAIN STAT");}
                B(conceptPlan,258,530,1146,224);B(makeSet,1114,775,290,38);fullLevelValue.GuiPlain=true;fullLevelValue.GuiPointY=1;B(fullLevelValue,473,772,40,22);
            }else{B(scanOpen,258,344,170,38);B(scanPaste,441,344,170,38);B(scanHoyo,624,344,190,38);B(scanPic,258,408,450,370);B(conceptScan,732,408,672,296);B(scanMake,1122,775,282,38);}
            break;
        case 3:
            B(hadalTable,258,288,561,bodyBottom-288);hadalTable.GuiColumns=new[]{350,175};hadalTable.GuiExpandColumns=true;hadalTable.GuiSelection=true;hadalTable.GuiRowHeight=74;Card(843,288,561,bodyBottom-288);Field(zoneBox,871,415,505,"ZONE ID");B(setHadal,871,bodyBottom-166,270,38);hadalHint.Text="Find other zone IDs at endgame.moe ↗";hadalHint.GuiSize=13;hadalHint.GuiPointY=0;B(hadalHint,871,bodyBottom-68,505,26);break;
        }
    }
    void PaintCompactBody(Graphics g){if(!CompactGui)return;float s=S;foreach(var r in conceptCards)GuiTheme.Card(g,new(r.X*s,(r.Y-70-guiScrollOffset)*s,r.Width*s,r.Height*s),GuiTheme.Surface,12*s);foreach(var l in conceptLabels){if(l.text=="Mindscape")GuiTheme.PointText(g,l.text,12,GuiTheme.Dim,new(l.x*s,(l.y-70-guiScrollOffset)*s),GuiScale.Dpi(DeviceDpi));else GuiTheme.Label(g,l.text,12,GuiTheme.Dim,new(l.x*s,(l.y-70-guiScrollOffset)*s,l.w*s,18*s),GuiScale.Dpi(DeviceDpi));}}
    void PaintConcept(Graphics g){
        float s=S;RectangleF R(float x,float y,float w,float h)=>new(x*s,y*s,w*s,h*s);
        void T(string t,float x,float y,float w,float h,float px,Color color,bool bold=false)=>GuiTheme.Label(g,t,px,color,R(x,y,w,h),GuiScale.Dpi(DeviceDpi),bold);
        void P(string t,float x,float y,float px,Color color,bool bold=false)=>GuiTheme.PointText(g,t,px,color,new(x*s,y*s),GuiScale.Dpi(DeviceDpi),bold);
        if(CompactGui){GuiTheme.PointText(g,"·",12,GuiTheme.Dim,new(399*S,42*S),GuiScale.Dpi(DeviceDpi));return;}
        foreach(var r in conceptCards)GuiTheme.Card(g,R(r.X,r.Y,r.Width,r.Height),GuiTheme.Surface,12*s);
        foreach(var l in conceptLabels)if(l.text=="Select a mindscape")P(l.text,l.x,l.y,14,GuiTheme.Dim);else T(l.text,l.x,l.y,l.w,18,12,GuiTheme.Dim);
        switch(page){case 1:P("Give a W-Engine",613,169,24,GuiTheme.Text,true);P("Modification level follows the selected weapon level.",613,443,13,GuiTheme.Dim);break;
        case 2:if(correcting&&scanSel>=0&&discMode.Selected==2){P("Slot "+scanned[scanSel].Slot+" · Review imported values",28,174,24,GuiTheme.Text,true);P("Roll count includes the starting roll.",28,448,13,GuiTheme.Dim);P("1 = starting roll; 2 = one upgrade.",28,477,13,GuiTheme.Dim);}else if(discMode.Selected==0)P("Substats",508,231,22,GuiTheme.Text,true);else if(discMode.Selected==1)P("1 roll includes the starting roll. Level:",20,637,12,GuiTheme.Dim);else{P("Click a disc to correct its values.",496,593,13,GuiTheme.Dim);}break;
        case 3:P("Set an entrance",613,179,23,GuiTheme.Text,true);P(hadalIndex>=0?"Selected: "+CtlData.Hadal[hadalIndex].name:"Choose a listed entrance or type a zone ID.",613,220,13,hadalIndex>=0?GuiTheme.Accent:GuiTheme.Dim);break;}
    }
}
