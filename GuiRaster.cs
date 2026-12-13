using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Runtime.CompilerServices;

namespace LiveMeter;

// GUI-only FreeType BASIC renderer. Reports and overlays must not use this class.
static class GuiRaster
{
    [StructLayout(LayoutKind.Sequential)]
    struct Metrics { public int X,Y,Width,Height,Ascender,Descender; public long Advance; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path,double size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Close(IntPtr font);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Measure(IntPtr font,[In] uint[] text,int count,out Metrics metrics);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Render(IntPtr font,[In] uint[] text,int count,float x,float y,[Out] byte[] mask,int width,int height,int stride,out Metrics metrics);
    static readonly object gate=new();
    static readonly IntPtr module=Load(); // Keep delegates, module and native faces alive for process lifetime.
    static readonly Open open=Marshal.GetDelegateForFunctionPointer<Open>(NativeLibrary.GetExport(module,"lm_font_open"));
    static readonly Close close=Marshal.GetDelegateForFunctionPointer<Close>(NativeLibrary.GetExport(module,"lm_font_close"));
    static readonly Measure measure=Marshal.GetDelegateForFunctionPointer<Measure>(NativeLibrary.GetExport(module,"lm_font_measure"));
    static readonly Render render=Marshal.GetDelegateForFunctionPointer<Render>(NativeLibrary.GetExport(module,"lm_font_render"));
    static readonly Dictionary<(float,bool),IntPtr> fonts=new();
    static readonly LinkedList<(float,bool)> fontAge=new();
    static readonly Dictionary<(float,bool),LinkedListNode<(float,bool)>> fontNodes=new();
    record Mask(byte[] Pixels,int Width,int Height,Metrics Bounds);
    readonly record struct Key(string Text,float Size,bool Bold,float X,float Y);
    static readonly Dictionary<Key,(Mask mask,LinkedListNode<Key> node)> masks=new();
    static readonly LinkedList<Key> order=new();
    static int cacheBytes;
    const int MaxMasks=512,MaxBytes=8*1024*1024;
    sealed record SurfaceContext(Bitmap Bitmap,Point OriginDevice,Point OriginLogical,float Scale,bool NativeEditor,float NativeCenter,Control Owner);
    static readonly ConditionalWeakTable<Graphics,SurfaceContext> surfaces=new();
    readonly record struct ShapeKey(GuiShapes.Mask Mask,int Color,float Scale,int Width,int Height,float PhaseX,float PhaseY);
    sealed record BinaryFlag(bool Value);
    static readonly ConditionalWeakTable<GuiShapes.Mask,BinaryFlag> binaryMasks=new();
    static readonly Dictionary<ShapeKey,(Bitmap Bitmap,LinkedListNode<ShapeKey> Node)> shapeImages=new();
    static readonly LinkedList<ShapeKey> shapeAge=new();static long shapeBytes;
    const int ShapeCacheBytes=32*1024*1024,ShapeCacheCount=64;
    public static int Dpi(Graphics g)=>surfaces.TryGetValue(g,out var context)&&context.Scale>0?(int)Math.Round(96*context.Scale):(int)Math.Round(g.DpiX);

    // Own the destination pixels so text can blend against the actual cards/background. Reading
    // a GDI+ Graphics through GetHdc does not expose its existing image pixels reliably.
    public static void WithSurface(Graphics destination,Size size,Color background,Action<Graphics> paint)
        =>WithSurfaceCore(destination,size,null,background,paint,Point.Empty,Point.Empty,0,false,float.NaN);
    public static void WithSurface(Graphics destination,Control owner,Color background,Action<Graphics> paint)
    {
        var origin=Origin(owner);float scale=GuiScale.Dpi(owner.DeviceDpi)/96f;
        WithSurfaceCore(destination,owner.ClientSize,null,background,paint,origin,LogicalOrigin(origin,scale),scale,owner is TextBox,EditorCenter(owner,scale),owner);
    }
    public static void WithSurface(Graphics destination,Control owner,Rectangle area,Color background,Action<Graphics> paint)
    {
        if(area.Width<=0||area.Height<=0)return;
        var origin=Origin(owner);origin.Offset(area.Location);float scale=GuiScale.Dpi(owner.DeviceDpi)/96f;
        WithSurfaceCore(destination,area.Size,area,background,paint,origin,LogicalOrigin(origin,scale),scale,owner is TextBox,EditorCenter(owner,scale),owner);
    }
    static Point Origin(Control owner)
    {
        ArgumentNullException.ThrowIfNull(owner);var at=owner.PointToScreen(Point.Empty);
        var form=owner.FindForm();var root=form?.PointToScreen(Point.Empty)??at;
        return new Point(at.X-root.X,at.Y-root.Y);
    }
    static float EditorCenter(Control owner,float scale){if(owner is not GuiTextBox||owner.Parent is not Field parent)return float.NaN;var p=Origin(parent);return (float)(Math.Round(p.Y/scale)+Math.Round(parent.Height/scale)/2);}
    static Point LogicalOrigin(Point origin,float scale)=>new((int)Math.Round(origin.X/scale),(int)Math.Round(origin.Y/scale));
    // Rectangle destination, local paint coordinates (0,0 ... area.Width,area.Height).
    public static void WithSurface(Graphics destination,Rectangle area,Color background,Action<Graphics> paint)
    {
        if(area.Width<=0||area.Height<=0)return;
        WithSurfaceCore(destination,area.Size,area,background,paint,area.Location,area.Location,0,false,float.NaN);
    }
    static void WithSurfaceCore(Graphics destination,Size size,Rectangle? clip,Color background,Action<Graphics> paint,Point originDevice,Point originLogical,float scale,bool nativeEditor,float nativeCenter,Control owner=null)
    {
        ArgumentNullException.ThrowIfNull(destination);ArgumentNullException.ThrowIfNull(paint);
        if(size.Width<=0||size.Height<=0)return;
        using var bitmap=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppRgb);
        using(var graphics=Graphics.FromImage(bitmap)){
            if(owner==null||!GuiGlass.PaintBackground(graphics,owner,originDevice,size,background))graphics.Clear(background);graphics.SmoothingMode=destination.SmoothingMode;
            graphics.PixelOffsetMode=destination.PixelOffsetMode;graphics.InterpolationMode=destination.InterpolationMode;
            graphics.TextRenderingHint=destination.TextRenderingHint;
            surfaces.Add(graphics,new SurfaceContext(bitmap,originDevice,originLogical,scale,nativeEditor,nativeCenter,owner));
            if(owner!=null)GuiOverflow.Begin(owner);
            try{paint(graphics);if(owner!=null&&!clip.HasValue)GuiOverflow.PaintChildren(graphics,owner,(mask,x,y,dpi,color)=>PaintGlobalShape(graphics,mask,x,y,dpi,color));graphics.Flush(FlushIntention.Sync);}
            finally{if(owner!=null)GuiOverflow.End(owner);surfaces.Remove(graphics);}
        }
        var state=destination.Save();
        try{if(clip.HasValue)destination.SetClip(clip.Value,CombineMode.Intersect);destination.CompositingMode=CompositingMode.SourceCopy;destination.SmoothingMode=SmoothingMode.None;destination.InterpolationMode=InterpolationMode.NearestNeighbor;destination.PixelOffsetMode=PixelOffsetMode.Half;destination.DrawImageUnscaled(bitmap,clip?.X??0,clip?.Y??0);}
        finally{destination.Restore(state);}
    }

    // Physical/logical origins are relative to the root Form client.
    internal static (Bitmap Bitmap,Point OriginDevice,Point OriginLogical,float Scale) SurfaceInfo(Graphics g)
    {
        if(!surfaces.TryGetValue(g,out var context))throw new InvalidOperationException("GUI pixels require GuiRaster.WithSurface.");
        return (context.Bitmap,context.OriginDevice,context.OriginLogical,context.Scale>0?context.Scale:Dpi(g)/96f);
    }
    /// <summary>Resets a surface to its background token: the window mesh plus that token's glass tint.</summary>
    public static void ClearSurface(Graphics g,Color token)
    {
        if(surfaces.TryGetValue(g,out var context)&&context.Owner!=null&&GuiGlass.PaintBackground(g,context.Owner,context.OriginDevice,context.Bitmap.Size,token))return;
        g.Clear(token);
    }
    public static float Scale(Graphics g)=>surfaces.TryGetValue(g,out var context)&&context.Scale>0?context.Scale:Dpi(g)/96f;
    public static Point LogicalOrigin(Graphics g)=>surfaces.TryGetValue(g,out var context)?context.OriginLogical:Point.Empty;
    public static Point OriginDevice(Graphics g)=>surfaces.TryGetValue(g,out var context)?context.OriginDevice:Point.Empty;
    public static void PaintGlobalShape(Graphics g,GuiShapes.Mask mask,int logicalX,int logicalY,int dpi,Color color)
    {
        if(!surfaces.TryGetValue(g,out var context))throw new InvalidOperationException("Global GUI shapes require GuiRaster.WithSurface.");
        float scale=context.Scale>0?context.Scale:dpi/96f;
        PaintShape(g,mask,new PointF((logicalX-context.OriginLogical.X)*scale,(logicalY-context.OriginLogical.Y)*scale),dpi,color);
    }

    static IntPtr Load()
    {
        using var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("gui.raster.dll")
            ?? throw new InvalidOperationException("The GUI FreeType renderer resource gui.raster.dll is missing.");
        using var data=new MemoryStream();stream.CopyTo(data);byte[] bytes=data.ToArray();
        string hash=Convert.ToHexString(SHA256.HashData(bytes));
        string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LiveMeter","gui-raster",hash);
        Directory.CreateDirectory(folder);string path=Path.Combine(folder,"livemeter_gui_raster.dll");
        bool valid=false;
        try { valid=File.Exists(path)&&CryptographicOperations.FixedTimeEquals(SHA256.HashData(File.ReadAllBytes(path)),SHA256.HashData(bytes)); } catch(IOException) { }
        if(!valid) {
            string temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
            try { File.WriteAllBytes(temp,bytes);File.Move(temp,path,true); }
            finally { if(File.Exists(temp))File.Delete(temp); }
        }
        // Restrict dependency lookup to this exact DLL's folder and Windows system directories.
        var handle=LoadLibraryEx(path,IntPtr.Zero,0x100|0x800);
        if(handle==IntPtr.Zero)throw new InvalidOperationException("Cannot load the embedded GUI FreeType renderer.",new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
        return handle;
    }
    static IntPtr Font(float size,bool bold)
    {
        if(!float.IsFinite(size)||size<=0||size>256)throw new ArgumentOutOfRangeException(nameof(size));
        var key=(size,bold);if(fonts.TryGetValue(key,out var font)){fontAge.Remove(fontNodes[key]);fontAge.AddLast(fontNodes[key]);return font;}
        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts),bold?"seguisb.ttf":"segoeui.ttf");
        if(!File.Exists(path))throw new FileNotFoundException("The concept's exact Segoe UI font is required for GUI rendering.",path);
        font=open(path,size);if(font==IntPtr.Zero)throw new InvalidOperationException("FreeType could not open GUI font: "+path);
        if(fonts.Count>=128){var oldest=fontAge.First.Value;close(fonts[oldest]);fonts.Remove(oldest);fontNodes.Remove(oldest);fontAge.RemoveFirst();}
        fonts.Add(key,font);fontNodes.Add(key,fontAge.AddLast(key));return font;
    }
    static uint[] Codepoints(string text)=>text.EnumerateRunes().Select(r=>(uint)r.Value).ToArray();
    static Metrics Bounds(string text,float size,bool bold)
    {
        uint[] points=Codepoints(text);int error=measure(Font(size,bold),points,points.Length,out var m);
        if(error!=0)throw new InvalidOperationException("GUI font measurement failed: "+error);return m;
    }
    public static Size InkSize(string text,float logicalpx,bool bold=false)
    {
        if(string.IsNullOrEmpty(text))return Size.Empty;
        lock(gate){var bounds=Bounds(text,logicalpx,bold);return new Size(bounds.Width,bounds.Height);}
    }
    public static double AdvanceWidth(string text,float logicalpx,bool bold=false)
    {
        if(string.IsNullOrEmpty(text))return 0;
        lock(gate)return Bounds(text,logicalpx,bold).Advance/64d;
    }
    static Mask GetMask(string text,float size,bool bold,float fx,float fy)
    {
        var key=new Key(text,size,bold,fx,fy);
        if(masks.TryGetValue(key,out var old)){order.Remove(old.node);order.AddLast(old.node);return old.mask;}
        var points=Codepoints(text);var font=Font(size,bold);
        int error=measure(font,points,points.Length,out var b);if(error!=0)throw new InvalidOperationException("GUI font measurement failed: "+error);
        int w=b.Width+(int)Math.Ceiling(fx),h=b.Height+(int)Math.Ceiling(fy);
        if(w<=0||h<=0)return new(Array.Empty<byte>(),0,0,b);
        if((long)w*h>16*1024*1024)throw new InvalidOperationException("GUI text mask exceeds the supported size.");
        byte[] pixels=new byte[w*h];error=render(font,points,points.Length,fx,fy,pixels,w,h,w,out b);
        if(error!=0)throw new InvalidOperationException("GUI font rasterization failed: "+error);
        var mask=new Mask(pixels,w,h,b);
        if(pixels.Length<=MaxBytes){
            while(order.Count>0&&(masks.Count>=MaxMasks||cacheBytes+pixels.Length>MaxBytes)){
                var first=order.First;cacheBytes-=masks[first.Value].mask.Pixels.Length;masks.Remove(first.Value);order.RemoveFirst();
            }
            var node=order.AddLast(key);masks.Add(key,(mask,node));cacheBytes+=pixels.Length;
        }
        return mask;
    }

    public static void Label(Graphics g,string text,float logicalpx,Color color,RectangleF devicebox,int dpi,bool bold=false,bool center=false,bool right=false)
    {
        if(string.IsNullOrEmpty(text)||color.A==0||devicebox.Width<=0||devicebox.Height<=0)return;
        float scale=dpi/96f;if(scale<=0)throw new ArgumentOutOfRangeException(nameof(dpi));
        if(Math.Abs(scale-1)>0.0001f){
            lock(gate){var b=Bounds(text,logicalpx*scale,bold);
                float x=(right?devicebox.Right-b.Width:center?devicebox.X+(devicebox.Width-b.Width)/2:devicebox.X)-b.X;
                float cy=devicebox.Y+devicebox.Height/2;
                if(surfaces.TryGetValue(g,out var context)&&context.NativeEditor&&!float.IsNaN(context.NativeCenter))cy=context.NativeCenter*scale-context.OriginDevice.Y;
                var v=Bounds("H",logicalpx*scale,bold);float y=cy-v.Height/2f-v.Y;var clip=devicebox;clip.Inflate(scale,scale);
                Paint(g,text,logicalpx,color,new(x/scale,y/scale),scale,bold,clip,true);
            }return;
        }
        lock(gate){var b=Bounds(text,logicalpx,bold);
            float Snap(float value)=>(float)(Math.Round(value*2)/2);
            float x=(right?Snap(devicebox.Right/scale)-b.Width:center?Snap((devicebox.X+devicebox.Width/2)/scale)-b.Width/2f:Snap(devicebox.X/scale))-b.X;
            // Snap in the global logical grid: rounding a native textbox's local center first
            // can introduce half a logical pixel when its rounded physical origin is off-phase.
            float centerY=surfaces.TryGetValue(g,out var surface)&&surface.Scale>0&&surface.NativeEditor?
                (float.IsNaN(surface.NativeCenter)?Snap((surface.OriginDevice.Y+devicebox.Y+devicebox.Height/2)/surface.Scale):surface.NativeCenter)-surface.OriginLogical.Y:
                Snap((devicebox.Y+devicebox.Height/2)/scale);
            var v=Bounds("H",logicalpx,bold);float y=centerY-v.Height/2f-v.Y;
            // Permit the fractional mask's extra edge pixel without allowing long cell text to
            // spill into adjacent columns. Floor preserves placement across translated controls.
            var inkClip=devicebox;inkClip.Inflate(scale,scale);
            Paint(g,text,logicalpx,color,new(x,y),scale,bold,inkClip,true);
        }
    }
    // PointF is the concept's device-coordinate top-left text anchor (Pillow default 'la'), not ink origin.
    public static void Text(Graphics g,string text,float logicalpx,Color color,PointF deviceAnchor,int dpi,bool bold=false)
    {
        if(string.IsNullOrEmpty(text)||color.A==0)return;float scale=dpi/96f;
        if(scale<=0)throw new ArgumentOutOfRangeException(nameof(dpi));
        lock(gate)Paint(g,text,logicalpx,color,new(deviceAnchor.X/scale,deviceAnchor.Y/scale),scale,bold,null);
    }
    static void Paint(Graphics g,string text,float size,Color color,PointF anchor,float scale,bool bold,RectangleF? labelClip,bool translatedBox=false)
    {
        if(!surfaces.TryGetValue(g,out var context))throw new InvalidOperationException("GUI raster text must be painted inside GuiRaster.WithSurface.");
        if(context.Scale>0)scale=context.Scale;
        bool native=Math.Abs(scale-1)>0.0001f;
        // Rasterize the glyph itself at device resolution. Enlarging a 96-DPI mask
        // reproduces a screenshot's pixels but creates blocky text on scaled displays.
        if(native){size*=scale;anchor=new PointF(anchor.X*scale,anchor.Y*scale);}
        float ix=(float)(translatedBox?Math.Floor(anchor.X):Math.Truncate(anchor.X)),iy=(float)(translatedBox?Math.Floor(anchor.Y):Math.Truncate(anchor.Y));
        var mask=GetMask(text,size,bold,anchor.X-ix,anchor.Y-iy);if(mask.Width==0||mask.Height==0)return;
        int logicalX=context.OriginLogical.X+(int)ix+mask.Bounds.X,logicalY=context.OriginLogical.Y+(int)iy+mask.Bounds.Y;
        int Edge(int logical,int physicalOrigin)=>(int)Math.Ceiling(logical*scale-.5)-physicalOrigin;
        var area=native?new Rectangle((int)ix+mask.Bounds.X,(int)iy+mask.Bounds.Y,mask.Width,mask.Height):Rectangle.FromLTRB(Edge(logicalX,context.OriginDevice.X),Edge(logicalY,context.OriginDevice.Y),
            Edge(logicalX+mask.Width,context.OriginDevice.X),Edge(logicalY+mask.Height,context.OriginDevice.Y));
        using var region=g.Clip.Clone();if(labelClip.HasValue)region.Intersect(labelClip.Value);
        var visible=Rectangle.Intersect(area,Rectangle.Ceiling(g.VisibleClipBounds));if(visible.Width<=0||visible.Height<=0)return;
        using var transform=g.Transform;
        if(!transform.IsIdentity)throw new InvalidOperationException("GUI raster text requires device coordinates and an identity Graphics transform.");
        g.Flush(FlushIntention.Sync);
        using var bitmap=context.Bitmap.Clone(visible,PixelFormat.Format32bppRgb);
        var bits=bitmap.LockBits(new(0,0,visible.Width,visible.Height),ImageLockMode.ReadWrite,PixelFormat.Format32bppRgb);
        try{
            byte[] row=new byte[bits.Stride];
            for(int y=0;y<visible.Height;y++){
                var ptr=IntPtr.Add(bits.Scan0,y*bits.Stride);Marshal.Copy(ptr,row,0,row.Length);
                int my=native?visible.Y+y-area.Y:(int)Math.Floor((context.OriginDevice.Y+visible.Y+y+.5)/scale)-logicalY;
                for(int x=0;x<visible.Width;x++){
                    int dx=visible.X+x,dy=visible.Y+y;if(!region.IsVisible(dx+.5f,dy+.5f))continue;
                    int mx=native?dx-area.X:(int)Math.Floor((context.OriginDevice.X+dx+.5)/scale)-logicalX;
                    if(mx<0||my<0||mx>=mask.Width||my>=mask.Height)continue;
                    int a=mask.Pixels[my*mask.Width+mx];
                    if(color.A!=255)a=Divide255(a*color.A);if(a==0)continue;
                    row[x*4]=Blend(row[x*4],color.B,a);row[x*4+1]=Blend(row[x*4+1],color.G,a);row[x*4+2]=Blend(row[x*4+2],color.R,a);
                }
                Marshal.Copy(row,0,ptr,row.Length);
            }
        }finally{bitmap.UnlockBits(bits);}
        // Use the GDI+ destination pipeline: GetHdc may expose a temporary write surface for an
        // image Graphics. This opaque RGB copy performs no second coverage blend or resampling.
        var state=g.Save();
        try{g.CompositingMode=CompositingMode.SourceCopy;g.SmoothingMode=SmoothingMode.None;g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;g.DrawImageUnscaled(bitmap,visible.X,visible.Y);}
        finally{g.Restore(state);}
    }
    static int Divide255(int value){int t=value+128;return ((t>>8)+t)>>8;}
    public static void RoundRect(Graphics g,RectangleF devicebox,Color fill,float radius,bool border=true,Color? borderColor=null)
    {
        if(devicebox.Width<0||devicebox.Height<0||!float.IsFinite(radius)||radius<0)return;
        if(!surfaces.TryGetValue(g,out var context))throw new InvalidOperationException("GUI raster shapes must be painted inside GuiRaster.WithSurface.");
        float scale=context.Scale>0?context.Scale:Dpi(g)/96f;
        if(Math.Abs(scale-1)>0.0001f){
            var state=g.Save();try{
                g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                var box=devicebox;float inset=border?scale/2:0;box.Inflate(-inset,-inset);
                if(box.Width<=0||box.Height<=0)return;
                using var path=Theme.Round(box,Math.Max(0,radius-inset));using var brush=new SolidBrush(fill);g.FillPath(brush,path);
                if(border){using var pen=new Pen(borderColor??Color.FromArgb(43,46,58),scale);g.DrawPath(pen,path);}
            }finally{g.Restore(state);}return;
        }
        double x0=context.OriginLogical.X+devicebox.X/scale,y0=context.OriginLogical.Y+devicebox.Y/scale;
        double x1=context.OriginLogical.X+devicebox.Right/scale,y1=context.OriginLogical.Y+devicebox.Bottom/scale;
        double diameter=Math.Min(Math.Min(x1-x0,y1-y0),2d*radius/scale);
        int left=(int)Math.Round(x0),top=(int)Math.Round(y0),right=(int)Math.Round(x1),bottom=(int)Math.Round(y1);
        bool fullX=diameter>=right-left-1;if(fullX)diameter=right-left;
        bool fullY=diameter>=bottom-top-1;if(fullY)diameter=bottom-top;
        bool oval=fullX&&fullY;
        bool rectangle=!oval&&diameter==0;
        if(oval||rectangle){left=(int)x0;top=(int)y0;right=(int)x1;bottom=(int)y1;}
        if(right<left||bottom<top)return;
        int width=right-left,height=bottom-top;
        var origin=new PointF((left-context.OriginLogical.X)*scale,(top-context.OriginLogical.Y)*scale);
        var mask=oval?GuiShapes.Ellipse(width,height):rectangle?GuiShapes.RectangleMask(width,height):GuiShapes.Round(width,height,diameter/2);
        PaintShape(g,mask,origin,(int)Math.Round(scale*96),fill);
        if(border){mask=oval?GuiShapes.Ellipse(width,height,true):rectangle?GuiShapes.RectangleMask(width,height,true):GuiShapes.Round(width,height,diameter/2,true);
            PaintShape(g,mask,origin,(int)Math.Round(scale*96),borderColor??Color.FromArgb(43,46,58));}
    }
    public static void PaintShape(Graphics g,GuiShapes.Mask mask,PointF deviceOrigin,int dpi,Color color)
    {
        ArgumentNullException.ThrowIfNull(mask);
        if(color.A==0||mask.Width<=0||mask.Height<=0)return;
        if((long)mask.Width*mask.Height!=mask.Pixels.Length)throw new ArgumentException("Invalid GUI shape mask.",nameof(mask));
        if(!surfaces.TryGetValue(g,out var context))throw new InvalidOperationException("GUI raster shapes must be painted inside GuiRaster.WithSurface.");
        float scale=context.Scale>0?context.Scale:dpi/96f;if(scale<=0)throw new ArgumentOutOfRangeException(nameof(dpi));
        using var transform=g.Transform;if(!transform.IsIdentity)throw new InvalidOperationException("GUI raster shapes require device coordinates and an identity Graphics transform.");
        int logicalX=context.OriginLogical.X+(int)Math.Truncate(deviceOrigin.X/scale),logicalY=context.OriginLogical.Y+(int)Math.Truncate(deviceOrigin.Y/scale);
        int Edge(int logical,int physicalOrigin)=>(int)Math.Ceiling(logical*scale-.5)-physicalOrigin;
        var area=Rectangle.FromLTRB(Edge(logicalX,context.OriginDevice.X),Edge(logicalY,context.OriginDevice.Y),Edge(logicalX+mask.Width,context.OriginDevice.X),Edge(logicalY+mask.Height,context.OriginDevice.Y));
        if(context.Owner!=null){var global=area;global.Offset(context.OriginDevice);GuiOverflow.Record(context.Owner,mask,logicalX,logicalY,dpi,color,global);}
        var visible=Rectangle.Intersect(area,Rectangle.Ceiling(g.VisibleClipBounds));if(visible.Width<=0||visible.Height<=0)return;
        if(color.A==255&&binaryMasks.GetValue(mask,m=>new BinaryFlag(!m.Pixels.AsSpan().ContainsAnyExcept((byte)0,(byte)255))).Value){
            PaintBinaryShape(g,mask,color,scale,area,context.OriginDevice,logicalX,logicalY);return;
        }
        using var region=g.Clip.Clone();g.Flush(FlushIntention.Sync);
        using var bitmap=context.Bitmap.Clone(visible,PixelFormat.Format32bppRgb);
        var bits=bitmap.LockBits(new(0,0,visible.Width,visible.Height),ImageLockMode.ReadWrite,PixelFormat.Format32bppRgb);
        try{
            byte[] row=new byte[bits.Stride];
            for(int y=0;y<visible.Height;y++){
                var ptr=IntPtr.Add(bits.Scan0,y*bits.Stride);Marshal.Copy(ptr,row,0,row.Length);
                int dy=visible.Y+y,my=(int)Math.Floor((context.OriginDevice.Y+dy+.5)/scale)-logicalY;
                for(int x=0;x<visible.Width;x++){
                    int dx=visible.X+x;if(!region.IsVisible(dx+.5f,dy+.5f))continue;
                    int mx=(int)Math.Floor((context.OriginDevice.X+dx+.5)/scale)-logicalX;
                    if(mx<0||my<0||mx>=mask.Width||my>=mask.Height)continue;
                    int alpha=mask.Pixels[my*mask.Width+mx];if(color.A!=255)alpha=Divide255(alpha*color.A);if(alpha==0)continue;
                    row[x*4]=Blend(row[x*4],color.B,alpha);row[x*4+1]=Blend(row[x*4+1],color.G,alpha);row[x*4+2]=Blend(row[x*4+2],color.R,alpha);
                }
                Marshal.Copy(row,0,ptr,row.Length);
            }
        }finally{bitmap.UnlockBits(bits);}
        var state=g.Save();
        try{g.CompositingMode=CompositingMode.SourceCopy;g.SmoothingMode=SmoothingMode.None;g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;g.DrawImageUnscaled(bitmap,visible.X,visible.Y);}
        finally{g.Restore(state);}
    }
    static void PaintBinaryShape(Graphics g,GuiShapes.Mask mask,Color color,float scale,Rectangle area,Point origin,int logicalX,int logicalY)
    {
        float phaseX=origin.X+area.X-logicalX*scale,phaseY=origin.Y+area.Y-logicalY*scale;
        var key=new ShapeKey(mask,color.ToArgb(),scale,area.Width,area.Height,phaseX,phaseY);
        // Keep a cached bitmap alive through its draw; eviction/disposal uses the same gate.
        lock(gate){
            Bitmap image;bool dispose=false;
            if(shapeImages.TryGetValue(key,out var hit)){shapeAge.Remove(hit.Node);shapeAge.AddLast(hit.Node);image=hit.Bitmap;}
            else{
                image=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppArgb);
                var bits=image.LockBits(new(0,0,image.Width,image.Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
                try{
                    byte[] row=new byte[bits.Stride];
                    for(int y=0;y<image.Height;y++){
                        Array.Clear(row);int my=(int)Math.Floor((y+phaseY+.5)/scale);
                        for(int x=0;x<image.Width;x++){
                            int mx=(int)Math.Floor((x+phaseX+.5)/scale);
                            if(mx<0||my<0||mx>=mask.Width||my>=mask.Height||mask.Pixels[my*mask.Width+mx]==0)continue;
                            row[x*4]=color.B;row[x*4+1]=color.G;row[x*4+2]=color.R;row[x*4+3]=255;
                        }
                        Marshal.Copy(row,0,IntPtr.Add(bits.Scan0,y*bits.Stride),row.Length);
                    }
                }finally{image.UnlockBits(bits);}
                long bytes=(long)image.Width*image.Height*4;
                if(bytes<=ShapeCacheBytes){
                    while(shapeAge.Count>0&&(shapeImages.Count>=ShapeCacheCount||shapeBytes+bytes>ShapeCacheBytes)){
                        var first=shapeAge.First;var old=shapeImages[first.Value].Bitmap;shapeBytes-=(long)old.Width*old.Height*4;shapeImages.Remove(first.Value);shapeAge.RemoveFirst();old.Dispose();
                    }
                    var node=shapeAge.AddLast(key);shapeImages.Add(key,(image,node));shapeBytes+=bytes;
                }else dispose=true;
            }
            var state=g.Save();
            try{g.CompositingMode=CompositingMode.SourceOver;g.SmoothingMode=SmoothingMode.None;g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;g.DrawImageUnscaled(image,area.X,area.Y);}
            finally{g.Restore(state);if(dispose)image.Dispose();}
        }
    }
    static byte Blend(byte background,byte foreground,int alpha)=> (byte)Divide255(background*(255-alpha)+foreground*alpha);
    [DllImport("kernel32",EntryPoint="LoadLibraryExW",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
}
