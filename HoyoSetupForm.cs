using System.Diagnostics;
namespace LiveMeter;
sealed class HoyoSetupForm : Form
{
    readonly Field uidField=new("Paste your user ID"),tokenField=new("Paste your token");
    TextBox uid=>uidField.Box;TextBox token=>tokenField.Box;
    public bool Changed;
    public HoyoSetupForm(float s,int dpi,string problem=null){
        Text="Connect HoYoLAB";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.CenterParent;BackColor=GuiTheme.Surface;ForeColor=GuiTheme.Text;AutoScaleMode=AutoScaleMode.None;KeyPreview=true;
        int P(float v)=>(int)Math.Round(v*s);ClientSize=new(P(815),P(715));
        var body=new Panel{Dock=DockStyle.Fill,AutoScroll=true,BackColor=GuiTheme.Surface,AutoScrollMinSize=new Size(P(815),P(715))};Controls.Add(body);body.Paint+=(_,e)=>GuiRaster.WithSurface(e.Graphics,body,GuiTheme.Bg,g=>GuiTheme.Card(g,new(0,0,P(814),P(714)),GuiTheme.Surface,18*s));
        void Label(string t,float x,float y,float w,float h,float px,bool bold=false,Color? color=null,bool point=false){var label=new GuiTextLabel{Text=t,PixelSize=px,Semibold=bold,PointAnchor=point,ForeColor=color??GuiTheme.Text,BackColor=GuiTheme.Surface};label.SetBounds(P(x),P(y),P(w),P(h));body.Controls.Add(label);}
        Label("Connect your HoYoLAB account",36,36,740,44,27,true,point:true);Label("One-time setup for reading your agents’ disc data.",36,86,740,28,15,false,GuiTheme.Dim,point:true);
        string[] steps={"1  Sign in to hoyolab.com in your browser.","2  Open developer tools → Application → Cookies.","3  Copy ltuid_v2 and ltoken_v2 from hoyolab.com.","4  Enable public Battle Chronicle in HoYoLAB privacy settings."};
        for(int i=0;i<steps.Length;i++)Label(steps[i],36,143+i*39,740,30,15,point:true);
        if(problem!=null)Label(problem,36,296,740,34,13,false,Color.FromArgb(255,177,139));
        Label("ltuid_v2",36,337,740,18,12,false,GuiTheme.Dim);uidField.SetBounds(P(36),P(361),P(740),P(42));body.Controls.Add(uidField);
        Label("ltoken_v2",36,432,740,18,12,false,GuiTheme.Dim);tokenField.SetBounds(P(36),P(456),P(740),P(42));body.Controls.Add(tokenField);token.UseSystemPasswordChar=true;
        GuiTheme.Apply(uidField);GuiTheme.Apply(tokenField);uidField.GuiBackColor=tokenField.GuiBackColor=GuiTheme.Surface;
        Label("Stored encrypted for your Windows user. Sent only to hoyolab.com.",36,540,740,28,12,false,GuiTheme.Dim,point:true);
        GuiDialogButton Button(string text,float x,float w,bool primary=false){var b=new GuiDialogButton(text,dpi,primary);b.SetBounds(P(x),P(616),P(w),P(38));body.Controls.Add(b);return b;}
        var open=Button("Open HoYoLAB",36,180);var forget=Button("Forget my cookie",232,226);var cancel=Button("Cancel",478,120);var save=Button("Save",614,164,true);
        var saved=HoyoApi.Load();if(saved!=null&&problem==null){uid.Text=saved.Value.uid;token.Text=saved.Value.token;}
        open.Click+=(_,_)=>{try{Process.Start(new ProcessStartInfo("https://www.hoyolab.com/"){UseShellExecute=true});}catch{}};
        void Save(){if(uid.Text.Trim().Length==0||token.Text.Trim().Length==0){MessageBox.Show(this,"Paste both values.","HoYoLAB cookie");return;}try{HoyoApi.Save(uid.Text.Trim(),token.Text.Trim());Changed=true;Close();}catch(Exception ex){MessageBox.Show(this,"Couldn't save that: "+ex.Message,"HoYoLAB cookie");}}
        save.Click+=(_,_)=>Save();cancel.Click+=(_,_)=>Close();forget.Enabled=HoyoApi.Saved;forget.Click+=(_,_)=>{HoyoApi.Forget();Changed=true;Close();};AcceptButton=save;CancelButton=cancel;cancel.DialogResult=DialogResult.Cancel;
        KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Escape)Close();};
        FormClosed+=(_,_)=>{if(Owner is MainForm parent)parent.SetGuiModalOpen(false);};
        Shown+=(_,_)=>{if(Owner is MainForm parent)parent.SetGuiModalOpen(true);var wa=Screen.FromControl(this).WorkingArea;if(Owner!=null&&Owner.ClientSize.Width>=P(1300)&&Owner.ClientSize.Height>=P(900))Location=Owner.PointToScreen(new Point(P(402),P(162)));if(Height>wa.Height-P(40))Height=wa.Height-P(40);if(Width>wa.Width-P(40))Width=wa.Width-P(40);Location=new Point(Math.Clamp(Left,wa.Left,Math.Max(wa.Left,wa.Right-Width)),Math.Clamp(Top,wa.Top,Math.Max(wa.Top,wa.Bottom-Height)));ApplyGuiRegion(GuiScale.Dpi(DeviceDpi)/96f);};
        SizeChanged+=(_,_)=>{if(IsHandleCreated)ApplyGuiRegion(GuiScale.Dpi(DeviceDpi)/96f);};
        DpiChanged+=(_,e)=>{float next=e.DeviceDpiNew/96f;float ratio=next/s;if(Math.Abs(ratio-1)>0.0001f)Scale(new SizeF(ratio,ratio));s=next;body.AutoScrollMinSize=new Size(P(815),P(715));ApplyGuiRegion(next);Invalidate(true);};
    }
    // Pillow's rounded rectangle includes its last row/column. Use the same binary
    // mask for the native window region rather than a separately rasterized GDI+ curve.
    void ApplyGuiRegion(float scale)
    {
        // Preserve the exact reference mask at 100%. At other scales generate the
        // native window region on the device grid instead of enlarging 1x steps.
        if(scale!=1f){ApplyNativeGuiRegion(scale);return;}
        int width=Math.Max(0,(int)Math.Round(ClientSize.Width/scale)-1),height=Math.Max(0,(int)Math.Round(ClientSize.Height/scale)-1);
        var mask=GuiShapes.Round(width,height,18);
        using var path=new System.Drawing.Drawing2D.GraphicsPath(System.Drawing.Drawing2D.FillMode.Winding);
        Rectangle pending=Rectangle.Empty;
        for(int py=0;py<ClientSize.Height;py++){
            int y=(int)Math.Floor((py+.5)/scale);if(y<0||y>=mask.Height)continue;
            int left=0,right=mask.Width-1;while(left<mask.Width&&mask.Pixels[y*mask.Width+left]==0)left++;while(right>=left&&mask.Pixels[y*mask.Width+right]==0)right--;
            if(right<left)continue;
            int x0=Math.Max(0,(int)Math.Ceiling(left*scale-.5)),x1=Math.Min(ClientSize.Width,(int)Math.Ceiling((right+1)*scale-.5));
            if(x1<=x0)continue;
            if(!pending.IsEmpty&&pending.X==x0&&pending.Right==x1&&pending.Bottom==py)pending.Height++;
            else{if(!pending.IsEmpty)path.AddRectangle(pending);pending=new Rectangle(x0,py,x1-x0,1);}
        }
        if(!pending.IsEmpty)path.AddRectangle(pending);
        var old=Region;Region=new Region(path);old?.Dispose();
    }
    void ApplyNativeGuiRegion(float scale)
    {
        var mask=GuiShapes.Round(Math.Max(0,ClientSize.Width-1),Math.Max(0,ClientSize.Height-1),18*scale);
        using var path=new System.Drawing.Drawing2D.GraphicsPath(System.Drawing.Drawing2D.FillMode.Winding);
        Rectangle pending=Rectangle.Empty;
        for(int y=0;y<mask.Height;y++){
            int left=0,right=mask.Width-1;
            while(left<mask.Width&&mask.Pixels[y*mask.Width+left]==0)left++;
            while(right>=left&&mask.Pixels[y*mask.Width+right]==0)right--;
            if(right<left)continue;
            if(!pending.IsEmpty&&pending.X==left&&pending.Right==right+1&&pending.Bottom==y)pending.Height++;
            else{if(!pending.IsEmpty)path.AddRectangle(pending);pending=new Rectangle(left,y,right-left+1,1);}
        }
        if(!pending.IsEmpty)path.AddRectangle(pending);
        var old=Region;Region=new Region(path);old?.Dispose();
    }
    protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);GuiRaster.WithSurface(e.Graphics,this,GuiTheme.Surface,g=>GuiTheme.Card(g,new(0,0,Width-1,Height-1),GuiTheme.Surface,18*GuiScale.Dpi(DeviceDpi)/96f));}
}
sealed class GuiDialogButton : Button
{
    readonly int dpi;readonly bool primary;
    public GuiDialogButton(string text,int dpi,bool primary){Text=text;this.dpi=dpi;this.primary=primary;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseMnemonic=false;Cursor=Cursors.Hand;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);}
    protected override void OnPaint(PaintEventArgs e)=>GuiRaster.WithSurface(e.Graphics,this,GuiTheme.Surface,g=>{float s=GuiScale.Dpi(DeviceDpi)/96f;GuiTheme.Card(g,new(0,0,Width,Height),primary?GuiTheme.Accent:Color.FromArgb(35,37,48),8*s,!primary);GuiTheme.Label(g,Text,14,Enabled?(primary?GuiTheme.Bg:GuiTheme.Text):GuiTheme.Dim,ClientRectangle,GuiScale.Dpi(DeviceDpi),true,true);if(Focused)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-4,-4));});
}

sealed class GuiTextLabel : Control
{
    public float PixelSize;public bool Semibold,PointAnchor;
    public GuiTextLabel(){DoubleBuffered=true;TabStop=false;}
    protected override void OnPaint(PaintEventArgs e)=>GuiRaster.WithSurface(e.Graphics,this,BackColor,g=>{if(PointAnchor)GuiTheme.PointText(g,Text,PixelSize,ForeColor,Point.Empty,GuiScale.Dpi(DeviceDpi),Semibold);else GuiTheme.Label(g,Text,PixelSize,ForeColor,ClientRectangle,GuiScale.Dpi(DeviceDpi),Semibold);});
}
