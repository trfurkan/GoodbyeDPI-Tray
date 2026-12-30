// The part of System.Drawing the app's windows use, drawn with Skia. Copyright 2026 Furkan (trfurkan), Apache License 2.0.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SkiaSharp;

namespace System.Drawing {
 [Flags] public enum FontStyle { Regular=0,Bold=1,Italic=2,Underline=4 }
 public enum GraphicsUnit { World,Display,Pixel,Point }
 public enum ContentAlignment { TopLeft=1,TopCenter=2,TopRight=4,MiddleLeft=16,MiddleCenter=32,MiddleRight=64,BottomLeft=256,BottomCenter=512,BottomRight=1024 }
 [Flags] public enum StringFormatFlags { MeasureTrailingSpaces=2048 }
 public sealed class StringFormat : IDisposable { public static StringFormat GenericTypographic=>new StringFormat(); public StringFormatFlags FormatFlags; public object Clone()=>new StringFormat(); public void Dispose() { } }

 public sealed class FontFamily {
  // Segoe UI is Windows' own. Noto Sans is the closest face every Linux desktop has; it runs a little wider, so it is
  // set slightly smaller, which keeps every text inside the room the windows give it.
  static readonly string[] Sans={"Noto Sans","Open Sans","Liberation Sans","DejaVu Sans"}, Mono={"Noto Sans Mono","JetBrains Mono","Liberation Mono","DejaVu Sans Mono"};
  public string Name { get; }
  internal readonly bool Semibold,Monospace; internal readonly string Face; internal readonly float Scale=1;
  static readonly Dictionary<string,FontFamily> known=new();
  public FontFamily(string name) {
   Name=name; Semibold=name.EndsWith(" Semibold"); Monospace=name=="Consolas";
   if(name.StartsWith("Segoe UI") && Installed(name.Replace(" Semibold",""))) { Face="Segoe UI"; return; }
   if(Monospace && Installed(name)) { Face=name; return; }
   Face=(Monospace?Mono:Sans).FirstOrDefault(Installed) ?? (Monospace?"monospace":"sans-serif"); Scale=Monospace?0.92f:.92f;
  }
  static bool Installed(string face) { using var type=SKFontManager.Default.MatchFamily(face); return type!=null && type.FamilyName.Equals(face,StringComparison.OrdinalIgnoreCase); }
  public static FontFamily GenericSansSerif=>Get("Segoe UI");
  // The icon font is named here so the app asks for it; Glyphs draws its few symbols as shapes.
  public static FontFamily[] Families=>new[]{Get("Segoe UI"),Get("Segoe Fluent Icons")};
  internal static FontFamily Get(string name) { lock(known) { if(!known.TryGetValue(name,out var f)) known[name]=f=new FontFamily(name); return f; } }
 }
 public sealed class Font : IDisposable {
  public FontFamily FontFamily { get; } public float Size { get; } public FontStyle Style { get; } public GraphicsUnit Unit { get; }
  public string Name=>FontFamily.Name;
  static readonly Dictionary<string,SKTypeface> faces=new();
  internal readonly SKPaint Paint; internal readonly float Ascent,Line;
  public Font(FontFamily family,float size,FontStyle style=FontStyle.Regular,GraphicsUnit unit=GraphicsUnit.Point) {
   FontFamily=FontFamily.Get(family.Name); Size=size; Style=style; Unit=unit;
   Paint=new SKPaint { Typeface=Face(FontFamily,(style&FontStyle.Bold)!=0),TextSize=Em*FontFamily.Scale,IsAntialias=true,SubpixelText=true,LcdRenderText=false,HintingLevel=SKPaintHinting.Slight };
   var m=Paint.FontMetrics; Ascent=-m.Ascent; Line=m.Descent-m.Ascent+m.Leading;
  }
  public Font(FontFamily family,float size,GraphicsUnit unit) : this(family,size,FontStyle.Regular,unit) { }
  public Font(string family,float size,FontStyle style=FontStyle.Regular) : this(FontFamily.Get(family),size,style) { }
  public Font(Font prototype,FontStyle style) : this(prototype.FontFamily,prototype.Size,style,prototype.Unit) { }
  internal float Em=>Unit==GraphicsUnit.Pixel?Size:Size*96/72f;
  static SKTypeface Face(FontFamily family,bool bold) {
   int weight=bold?700:family.Semibold?600:400; string key=family.Face+weight;
   lock(faces) { if(!faces.TryGetValue(key,out var face)) faces[key]=face=SKTypeface.FromFamilyName(family.Face,weight,5,SKFontStyleSlant.Upright) ?? SKTypeface.Default; return face; }
  }
  internal static SKPath Shape(string text,FontFamily family,FontStyle style,float em,PointF at) {
   using var paint=new SKPaint { Typeface=Face(FontFamily.Get(family.Name),(style&FontStyle.Bold)!=0),TextSize=em*family.Scale,IsAntialias=true };
   return paint.GetTextPath(text,at.X,at.Y-paint.FontMetrics.Ascent);
  }
  public int Height=>(int)Math.Ceiling(Line);
  // Letters the typeface lacks (rare in the app: arrows, check marks) come from whichever installed font has them.
  static readonly Dictionary<int,SKTypeface> spare=new();
  internal IEnumerable<(string Text,SKPaint Paint)> Runs(string text) {
   int start=0; SKTypeface current=Paint.Typeface;
   for(int i=0;i<=text.Length;) {
    SKTypeface face=null; int step=1;
    if(i<text.Length) {
     int code=text[i]; if(char.IsSurrogatePair(text,i)) { code=char.ConvertToUtf32(text[i],text[i+1]); step=2; }
     face=code<0x250 || Paint.Typeface.GetGlyph(code)!=0?Paint.Typeface:Spare(code);
    }
    if(face!=current) { if(i>start) yield return (text.Substring(start,i-start),With(current)); start=i; current=face; }
    i+=step;
   }
  }
  static SKTypeface Spare(int code) { lock(spare) { if(!spare.TryGetValue(code,out var f)) spare[code]=f=SKFontManager.Default.MatchCharacter(code) ?? SKTypeface.Default; return f; } }
  readonly Dictionary<IntPtr,SKPaint> variants=new();
  SKPaint With(SKTypeface face) { if(face==Paint.Typeface) return Paint; if(!variants.TryGetValue(face.Handle,out var p)) { variants[face.Handle]=p=Paint.Clone(); p.Typeface=face; } return p; }
  internal float Width(string text) { float w=0; foreach(var run in Runs(text)) w+=run.Paint.MeasureText(run.Text); return w; }
  public void Dispose() { } // fonts are few and often shared; Skia keeps them small
 }

 public abstract class Image : IDisposable {
  internal SKBitmap Pixels;
  public int Width=>Pixels.Width; public int Height=>Pixels.Height; public Size Size=>new(Width,Height);
  public static Image FromStream(Stream stream) { var data=SKBitmap.Decode(stream) ?? throw new ArgumentException("image"); return new Bitmap(data); }
  public void Save(string path,Imaging.ImageFormat format=null) { using var file=File.Create(path); Pixels.Encode(file,SKEncodedImageFormat.Png,100); }
  public void Dispose() { Pixels?.Dispose(); }
 }
 public sealed class Bitmap : Image {
  internal Bitmap(SKBitmap pixels) { Pixels=pixels; }
  static SKImageInfo Info(int w,int h)=>new(Math.Max(1,w),Math.Max(1,h),SKColorType.Bgra8888,SKAlphaType.Premul);
  public Bitmap(int width,int height,Imaging.PixelFormat format=0) { Pixels=new SKBitmap(Info(width,height)); Pixels.Erase(SKColors.Transparent); }
  public Bitmap(int width,int height,int stride,Imaging.PixelFormat format,IntPtr bits) { Pixels=new SKBitmap(); Pixels.InstallPixels(Info(width,height),bits,stride); }
  public Bitmap(Image source) : this(source,source.Width,source.Height) { }
  public Bitmap(Image source,int width,int height) : this(width,height) { using var g=Graphics.FromImage(this); g.DrawImage(source,new Rectangle(0,0,width,height)); }
  public Color GetPixel(int x,int y) { var c=Pixels.GetPixel(x,y); return Color.FromArgb(c.Alpha,c.Red,c.Green,c.Blue); }
 }
 public sealed class Icon : IDisposable,ICloneable {
  readonly byte[] data; readonly int size;
  public Icon(Stream stream,int width,int height) { using var copy=new MemoryStream(); stream.CopyTo(copy); data=copy.ToArray(); size=width; if(data.Length<6 || data[0]!=0 || data[1]!=0 || data[2]!=1) throw new ArgumentException("icon"); }
  Icon(byte[] data,int size) { this.data=data; this.size=size; }
  public Icon(Icon source,int width,int height) : this(source.data,width) { }
  public object Clone()=>new Icon(data,size);
  // The frame closest to the wanted size, from above when there is one.
  public Bitmap ToBitmap() {
   int count=BitConverter.ToUInt16(data,4), best=-1, bestWidth=0;
   for(int i=0;i<count;i++) { int w=data[6+i*16]; if(w==0) w=256; if(best<0 || (bestWidth<size?w>bestWidth:w>=size && w<bestWidth)) { best=i; bestWidth=w; } }
   if(best<0) throw new ArgumentException("icon");
   int at=6+best*16, length=BitConverter.ToInt32(data,at+8), offset=BitConverter.ToInt32(data,at+12);
   // Skia reads a whole .ico; a file with just this frame makes it pick the right one.
   var single=new byte[22+length]; Array.Copy(data,0,single,0,4); single[4]=1; Array.Copy(data,at,single,6,12); BitConverter.GetBytes(22).CopyTo(single,18); Array.Copy(data,offset,single,22,length);
   return new Bitmap(SKBitmap.Decode(single) ?? throw new ArgumentException("icon"));
  }
  internal byte[] Png(int pixels) { using var frame=new Icon(data,pixels).ToBitmap(); using var sized=new Bitmap(frame,pixels,pixels); using var image=SKImage.FromBitmap(sized.Pixels); using var png=image.Encode(); return png.ToArray(); }
  public void Dispose() { }
 }

 public abstract class Brush : IDisposable { internal abstract void Apply(SKPaint paint); public virtual void Dispose() { } }
 public sealed class SolidBrush : Brush { readonly Color color; public SolidBrush(Color c) { color=c; } internal override void Apply(SKPaint paint) { paint.Color=Graphics.Sk(color); } }
 public sealed class TextureBrush : Brush { readonly SKShader shader; public TextureBrush(Image image) { shader=SKShader.CreateBitmap(image.Pixels,SKShaderTileMode.Repeat,SKShaderTileMode.Repeat); } internal override void Apply(SKPaint paint) { paint.Color=SKColors.White; paint.Shader=shader; } public override void Dispose() { shader.Dispose(); } }
 public sealed class Pen : IDisposable {
  public Color Color { get; } public float Width { get; }
  public Drawing2D.LineCap StartCap,EndCap; public Drawing2D.LineJoin LineJoin; public Drawing2D.DashStyle DashStyle;
  public Pen(Color color,float width=1) { Color=color; Width=width; }
  internal void Apply(SKPaint paint) {
   paint.Color=Graphics.Sk(Color); paint.IsStroke=true; paint.StrokeWidth=Width; paint.StrokeCap=StartCap==Drawing2D.LineCap.Round?SKStrokeCap.Round:SKStrokeCap.Butt; paint.StrokeJoin=LineJoin==Drawing2D.LineJoin.Round?SKStrokeJoin.Round:SKStrokeJoin.Miter;
   if(DashStyle==Drawing2D.DashStyle.Dot) paint.PathEffect=SKPathEffect.CreateDash(new[]{Width,Width},0);
  }
  public void Dispose() { }
 }
 public sealed class Region : IDisposable { internal readonly SKPath Path; public Region(Drawing2D.GraphicsPath path) { Path=new SKPath(path.Path); } internal Region(SKPath path) { Path=path; } public void Dispose() { } }

 public sealed class Graphics : IDisposable {
  internal readonly SKCanvas Canvas; readonly bool owned; readonly SKMatrix origin; int states; readonly int floor;
  readonly SKPaint paint=new();
  public Drawing2D.SmoothingMode SmoothingMode { get; set; } public Drawing2D.PixelOffsetMode PixelOffsetMode { get; set; } public Drawing2D.InterpolationMode InterpolationMode { get; set; }
  internal Graphics(SKCanvas canvas,bool owned=false) { Canvas=canvas; this.owned=owned; origin=canvas.TotalMatrix; floor=canvas.Save(); }
  public static Graphics FromImage(Image image)=>new(new SKCanvas(image.Pixels),true);
  internal static SKColor Sk(Color c)=>new(c.R,c.G,c.B,c.A);
  internal static SKRect Sk(RectangleF r)=>new(r.X,r.Y,r.Right,r.Bottom);
  SKPaint With(Brush brush) { paint.Reset(); brush.Apply(paint); paint.IsAntialias=SmoothingMode==Drawing2D.SmoothingMode.AntiAlias; return paint; }
  SKPaint With(Pen pen) { paint.Reset(); pen.Apply(paint); paint.IsAntialias=SmoothingMode==Drawing2D.SmoothingMode.AntiAlias; return paint; }
  // GDI+ counts from the middle of a pixel unless told otherwise, so a 1 px line at x fills exactly pixel x.
  void Shape(Action<SKCanvas> draw) {
   if(PixelOffsetMode==Drawing2D.PixelOffsetMode.HighQuality) { draw(Canvas); return; }
   Canvas.Save(); Canvas.Translate(0.5f,0.5f); draw(Canvas); Canvas.Restore();
  }
  public void Clear(Color color) { Canvas.Clear(Sk(color)); }
  public void FillRectangle(Brush brush,RectangleF r) { var p=With(brush); Canvas.DrawRect(Sk(r),p); }
  public void FillRectangle(Brush brush,Rectangle r) { FillRectangle(brush,(RectangleF)r); }
  public void FillRectangle(Brush brush,float x,float y,float w,float h) { FillRectangle(brush,new RectangleF(x,y,w,h)); }
  public void FillEllipse(Brush brush,RectangleF r) { var p=With(brush); Shape(c=>c.DrawOval(Sk(r),p)); }
  public void FillEllipse(Brush brush,Rectangle r) { FillEllipse(brush,(RectangleF)r); }
  public void FillEllipse(Brush brush,float x,float y,float w,float h) { FillEllipse(brush,new RectangleF(x,y,w,h)); }
  public void FillPie(Brush brush,float x,float y,float w,float h,float start,float sweep) { var p=With(brush); Shape(c=>c.DrawArc(new SKRect(x,y,x+w,y+h),start,sweep,true,p)); }
  public void FillPath(Brush brush,Drawing2D.GraphicsPath path) { var p=With(brush); Shape(c=>c.DrawPath(path.Path,p)); }
  public void FillPolygon(Brush brush,PointF[] points) { using var path=Poly(points); path.Close(); var p=With(brush); Shape(c=>c.DrawPath(path,p)); }
  public void DrawPath(Pen pen,Drawing2D.GraphicsPath path) { var p=With(pen); Shape(c=>c.DrawPath(path.Path,p)); }
  public void DrawLine(Pen pen,float x1,float y1,float x2,float y2) { var p=With(pen); Shape(c=>c.DrawLine(x1,y1,x2,y2,p)); }
  public void DrawLine(Pen pen,PointF a,PointF b) { DrawLine(pen,a.X,a.Y,b.X,b.Y); }
  static SKPath Poly(PointF[] points) { var path=new SKPath(); path.MoveTo(points[0].X,points[0].Y); foreach(var q in points.Skip(1)) path.LineTo(q.X,q.Y); return path; }
  public void DrawLines(Pen pen,PointF[] points) { using var path=Poly(points); var p=With(pen); Shape(c=>c.DrawPath(path,p)); }
  public void DrawLines(Pen pen,Point[] points) { DrawLines(pen,Array.ConvertAll(points,p=>(PointF)p)); }
  public void DrawRectangle(Pen pen,float x,float y,float w,float h) { var p=With(pen); Shape(c=>c.DrawRect(x,y,w,h,p)); }
  public void DrawRectangle(Pen pen,Rectangle r) { DrawRectangle(pen,r.X,r.Y,r.Width,r.Height); }
  public void DrawEllipse(Pen pen,RectangleF r) { var p=With(pen); Shape(c=>c.DrawOval(Sk(r),p)); }
  public void DrawEllipse(Pen pen,float x,float y,float w,float h) { DrawEllipse(pen,new RectangleF(x,y,w,h)); }
  public void DrawArc(Pen pen,float x,float y,float w,float h,float start,float sweep) { var p=With(pen); Shape(c=>{ using var path=new SKPath(); path.AddArc(new SKRect(x,y,x+w,y+h),start,sweep); c.DrawPath(path,p); }); }
  public void DrawImage(Image image,RectangleF r) { paint.Reset(); paint.IsAntialias=true; paint.FilterQuality=SKFilterQuality.High; Canvas.DrawBitmap(image.Pixels,Sk(r),paint); }
  public void DrawImage(Image image,Rectangle r) { DrawImage(image,(RectangleF)r); }
  public void DrawImage(Image image,float x,float y,float w,float h) { DrawImage(image,new RectangleF(x,y,w,h)); }
  public void DrawImage(Image image,Rectangle to,Rectangle from,GraphicsUnit unit) { Canvas.DrawBitmap(image.Pixels,Sk((RectangleF)from),Sk((RectangleF)to)); }
  public void TranslateTransform(float x,float y) { Canvas.Translate(x,y); }
  public void ScaleTransform(float x,float y) { Canvas.Scale(x,y); }
  public void RotateTransform(float degrees) { Canvas.RotateDegrees(degrees); }
  public void ResetTransform() { Canvas.SetMatrix(origin); }
  public int Save() { states++; return Canvas.Save(); }
  public void Restore(int state) { Canvas.RestoreToCount(state); states--; }
  // Skia can only narrow a clip, so replacing one goes back to the state before it.
  SKPath clip;
  public Region Clip { get=>new(clip==null?null:new SKPath(clip)); set { Back(); if(value?.Path!=null) SetClip(new Drawing2D.GraphicsPath(value.Path)); } }
  void Back() { var m=Canvas.TotalMatrix; if(states==0) { Canvas.RestoreToCount(floor); Canvas.Save(); } Canvas.SetMatrix(m); clip=null; }
  public void SetClip(Drawing2D.GraphicsPath path,Drawing2D.CombineMode mode=Drawing2D.CombineMode.Replace) { if(mode==Drawing2D.CombineMode.Replace) Back(); clip=path.Path; Canvas.ClipPath(path.Path,SKClipOperation.Intersect,SmoothingMode==Drawing2D.SmoothingMode.AntiAlias); }
  public void SetClip(Rectangle r,Drawing2D.CombineMode mode=Drawing2D.CombineMode.Replace) { var path=new Drawing2D.GraphicsPath(); path.AddRectangle(r); SetClip(path,mode); }
  internal void Text(bool keepTransform,Action<SKCanvas> draw) { if(keepTransform) { draw(Canvas); return; } var m=Canvas.TotalMatrix; Canvas.SetMatrix(origin); draw(Canvas); Canvas.SetMatrix(m); }
  // Taking the picture of a window (see Overlay.Snapshot) ends here: the window gives its own last frame.
  public IntPtr GetHdc()=>IntPtr.Zero; public void ReleaseHdc(IntPtr dc) { }
  public void CopyFromScreen(Point from,Point to,Size size) { System.Windows.Forms.Form.CopyScreen(this,new Rectangle(from,size),to); }
  public void Dispose() { Canvas.RestoreToCount(floor); if(owned) { Canvas.Flush(); Canvas.Dispose(); } paint.Dispose(); }
 }
}
namespace System.Drawing.Imaging {
 public enum PixelFormat { Undefined,Format32bppArgb,Format32bppPArgb }
 public sealed class ImageFormat { public static readonly ImageFormat Png=new(); }
}
namespace System.Drawing.Drawing2D {
 public enum SmoothingMode { None,AntiAlias } public enum PixelOffsetMode { None,HighQuality } public enum InterpolationMode { Default,HighQualityBicubic }
 public enum LineCap { Flat,Round } public enum LineJoin { Miter,Round } public enum DashStyle { Solid,Dot } public enum CombineMode { Replace,Intersect } public enum FillMode { Alternate,Winding }
 public sealed class Matrix : IDisposable { internal SKMatrix Value=SKMatrix.Identity; public void Translate(float x,float y) { Value=Value.PreConcat(SKMatrix.CreateTranslation(x,y)); } public void Dispose() { } }
 public sealed class ColorBlend { public Color[] Colors; public float[] Positions; }
 public sealed class LinearGradientBrush : Brush {
  readonly RectangleF box; public ColorBlend InterpolationColors;
  public LinearGradientBrush(RectangleF box,Color from,Color to,float angle) { this.box=box; InterpolationColors=new ColorBlend { Colors=new[]{from,to},Positions=new[]{0f,1f} }; }
  internal override void Apply(SKPaint paint) { paint.Color=SKColors.White; paint.Shader=SKShader.CreateLinearGradient(new SKPoint(box.Left,0),new SKPoint(box.Right,0),Array.ConvertAll(InterpolationColors.Colors,Graphics.Sk),InterpolationColors.Positions,SKShaderTileMode.Clamp); }
 }
 public sealed class GraphicsPath : IDisposable {
  internal readonly SKPath Path;
  public GraphicsPath(FillMode mode=FillMode.Alternate) { Path=new SKPath { FillType=SKPathFillType.EvenOdd }; }
  internal GraphicsPath(SKPath path) { Path=path; }
  bool open;
  void To(float x,float y) { if(open) Path.LineTo(x,y); else { Path.MoveTo(x,y); open=true; } }
  public void AddLine(PointF a,PointF b) { To(a.X,a.Y); Path.LineTo(b.X,b.Y); }
  public void AddLine(float x1,float y1,float x2,float y2) { AddLine(new PointF(x1,y1),new PointF(x2,y2)); }
  public void AddBezier(PointF a,PointF b,PointF c,PointF d) { To(a.X,a.Y); Path.CubicTo(b.X,b.Y,c.X,c.Y,d.X,d.Y); }
  public void AddBezier(float a,float b,float c,float d,float e,float f,float g,float h) { AddBezier(new PointF(a,b),new PointF(c,d),new PointF(e,f),new PointF(g,h)); }
  public void AddArc(float x,float y,float w,float h,float start,float sweep) { Path.ArcTo(new SKRect(x,y,x+w,y+h),start,sweep,!open); open=true; }
  public void AddEllipse(float x,float y,float w,float h) { Path.AddOval(new SKRect(x,y,x+w,y+h)); open=false; }
  public void AddRectangle(Rectangle r) { Path.AddRect(Graphics.Sk((RectangleF)r)); open=false; }
  public void AddPath(GraphicsPath other,bool connect) { Path.AddPath(other.Path); open=false; }
  public void AddString(string text,FontFamily family,int style,float em,PointF at,StringFormat format) { using var shape=Font.Shape(text,family,(FontStyle)style,em,at); Path.AddPath(shape); open=false; }
  public RectangleF GetBounds() { var b=Path.TightBounds; return new RectangleF(b.Left,b.Top,b.Width,b.Height); }
  public void Transform(Matrix m) { Path.Transform(m.Value); }
  public void CloseFigure() { if(open) Path.Close(); open=false; }
  public void Dispose() { Path.Dispose(); }
 }
}
namespace System.Windows.Forms {
 using System.Drawing;
 [Flags] public enum TextFormatFlags { Default=0,Top=0,Left=0,HorizontalCenter=1,Right=2,VerticalCenter=4,Bottom=8,WordBreak=16,NoPrefix=2048,TextBoxControl=8192,EndEllipsis=32768,PreserveGraphicsClipping=0x1000000,PreserveGraphicsTranslateTransform=0x2000000,NoPadding=0x10000000 }
 public static class TextRenderer {
  // GDI keeps a little room on both sides of a text: a sixth of the line height before it, a quarter after.
  static (int Left,int Right) Pad(Font font,TextFormatFlags flags) { if((flags&TextFormatFlags.NoPadding)!=0) return (0,0); float h=font.Em*1.33f/6; return ((int)Math.Ceiling(h),(int)Math.Ceiling(h*1.5f)); }
  internal static List<string> Lines(string text,Font font,float width,bool wrap) {
   var lines=new List<string>();
   foreach(string part in (text??"").Replace("\r","").Split('\n')) {
    if(!wrap || font.Width(part)<=width) { lines.Add(part); continue; }
    string rest=part;
    while(rest.Length>0) {
     // As many letters as fit, then back to the last space (or a cut inside a word longer than the line).
     int low=1, high=rest.Length; while(low<high) { int mid=(low+high+1)/2; if(font.Width(rest[..mid].TrimEnd(' '))<=width) low=mid; else high=mid-1; }
     int fit=low; if(fit<rest.Length) { int space=rest.LastIndexOf(' ',fit); if(space>0) fit=space+1; }
     lines.Add(rest[..fit]); rest=rest[fit..];
    }
   }
   return lines;
  }
  public static Size MeasureText(string text,Font font)=>MeasureText(text,font,new Size(int.MaxValue,int.MaxValue),TextFormatFlags.Default);
  public static Size MeasureText(Graphics g,string text,Font font,Size proposed,TextFormatFlags flags)=>MeasureText(text,font,proposed,flags);
  public static Size MeasureText(string text,Font font,Size proposed,TextFormatFlags flags) {
   if(String.IsNullOrEmpty(text)) return Size.Empty;
   if(Glyph(text)) return new Size((int)font.Em+4,font.Height);
   var pad=Pad(font,flags); bool wrap=(flags&TextFormatFlags.WordBreak)!=0 && proposed.Width>0;
   var lines=Lines(text,font,wrap?proposed.Width-pad.Left-pad.Right:float.MaxValue,wrap); float widest=0; foreach(string line in lines) widest=Math.Max(widest,font.Width(line.TrimEnd(' ')));
   return new Size((int)Math.Ceiling(widest)+pad.Left+pad.Right,lines.Count*font.Height);
  }
  static bool Glyph(string text)=>text.Length==1 && text[0]>=0xE000 && text[0]<=0xF8FF;
  public static void DrawText(Graphics g,string text,Font font,Point at,Color color,TextFormatFlags flags=TextFormatFlags.Default) { DrawText(g,text,font,new Rectangle(at,MeasureText(text,font,new Size(int.MaxValue,int.MaxValue),flags)),color,flags); }
  public static void DrawText(Graphics g,string text,Font font,Rectangle r,Color color,TextFormatFlags flags=TextFormatFlags.Default) {
   if(String.IsNullOrEmpty(text) || r.Width<=0 || r.Height<=0) return;
   g.Text((flags&TextFormatFlags.PreserveGraphicsTranslateTransform)!=0,canvas=>{
    if(Glyph(text)) { Glyphs.Draw(canvas,text[0],r,font.Em,Graphics.Sk(color)); return; }
    var pad=Pad(font,flags); float room=r.Width-pad.Left-pad.Right; bool wrap=(flags&TextFormatFlags.WordBreak)!=0, dots=(flags&TextFormatFlags.EndEllipsis)!=0;
    var lines=Lines(text,font,room+1,wrap); int height=font.Height;
    if(dots) {
     int shown=Math.Max(1,r.Height/height); if(wrap && lines.Count>shown) { string last=lines[shown-1]; lines.RemoveRange(shown-1,lines.Count-shown+1); lines.Add(last.TrimEnd(' ')+"…"); }
     for(int i=0;i<lines.Count;i++) if(font.Width(lines[i].TrimEnd(' '))>room+1) { string s=lines[i].TrimEnd('…',' '); while(s.Length>0 && font.Width(s+"…")>room+1) s=s[..^(s.Length>1 && char.IsSurrogatePair(s,s.Length-2)?2:1)]; lines[i]=s.TrimEnd(' ')+"…"; }
    }
    float total=lines.Count*height, y=(flags&TextFormatFlags.Bottom)!=0?r.Bottom-total:(flags&TextFormatFlags.VerticalCenter)!=0?r.Y+(r.Height-total)/2:r.Y;
    canvas.Save(); canvas.ClipRect(new SKRect(r.X,r.Y,r.Right,r.Bottom)); y=MathF.Floor(y);
    foreach(string raw in lines) {
     string line=raw.TrimEnd(' '); float x=(flags&TextFormatFlags.HorizontalCenter)!=0?r.X+(r.Width-font.Width(line)-pad.Right+pad.Left)/2:(flags&TextFormatFlags.Right)!=0?r.Right-pad.Right-font.Width(line):r.X+pad.Left;
     if(y+height>r.Y && y<r.Bottom) Draw(canvas,line,font,MathF.Round(x),y,color);
     y+=height;
    }
    canvas.Restore();
   });
  }
  internal static void Draw(SKCanvas canvas,string line,Font font,float x,float top,Color color) {
   float baseline=MathF.Round(top+font.Ascent);
   foreach(var run in font.Runs(line)) { run.Paint.Color=Graphics.Sk(color); canvas.DrawText(run.Text,x,baseline,run.Paint); x+=run.Paint.MeasureText(run.Text); }
  }
 }
 // The few symbols the app takes from Windows' icon font, drawn as lines on a 20-unit square.
 static class Glyphs {
  internal static void Draw(SKCanvas canvas,char code,Rectangle r,float em,SKColor color) {
   float s=em/20; canvas.Save(); canvas.Translate(r.X+(r.Width-em)/2f,r.Y+(r.Height-em)/2f); canvas.Scale(s);
   using var pen=new SKPaint { Color=color,IsAntialias=true,IsStroke=true,StrokeWidth=1.35f,StrokeCap=SKStrokeCap.Round,StrokeJoin=SKStrokeJoin.Round }; using var dot=new SKPaint { Color=color,IsAntialias=true };
   if(code=='') { canvas.DrawOval(new SKRect(1.5f,1.5f,18.5f,18.5f),pen); canvas.DrawOval(new SKRect(6.2f,1.5f,13.8f,18.5f),pen); canvas.DrawLine(2.4f,7,17.6f,7,pen); canvas.DrawLine(2.4f,13,17.6f,13,pen); }
   else if(code=='') { using var p=SKPath.ParseSvgPathData("M10 1.5C12 3.4 14.6 4.4 17.5 4.5V9.5C17.5 14 14.6 17 10 18.7C5.4 17 2.5 14 2.5 9.5V4.5C5.4 4.4 8 3.4 10 1.5Z"); canvas.DrawPath(p,pen); }
   else if(code=='') { canvas.DrawOval(new SKRect(1.5f,1.5f,18.5f,18.5f),pen); canvas.DrawLine(10,9,10,14,pen); canvas.DrawCircle(10,6,1,dot); }
   else if(code=='') { canvas.DrawOval(new SKRect(1.5f,1.5f,18.5f,18.5f),pen); using var p=SKPath.ParseSvgPathData("M7.4 7.7C7.4 4.4 12.6 4.4 12.6 7.7C12.6 9.6 10 9.7 10 11.8"); canvas.DrawPath(p,pen); canvas.DrawCircle(10,14.4f,1,dot); }
   else if(code=='') { using var p=SKPath.ParseSvgPathData("M7 5.5V3.5C7 2.7 7.7 2 8.5 2H15.5C16.3 2 17 2.7 17 3.5V13C17 13.8 16.3 14.5 15.5 14.5H13M4.5 5.5H11.5C12.3 5.5 13 6.2 13 7V16.5C13 17.3 12.3 18 11.5 18H4.5C3.7 18 3 17.3 3 16.5V7C3 6.2 3.7 5.5 4.5 5.5Z"); canvas.DrawPath(p,pen); }
   canvas.Restore();
  }
 }
}
