using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GoodbyeTray {
 // Fonts used while painting are made once and kept: creating a GDI font on every frame wastes handles and time.
 static class Fonts {
  static readonly Dictionary<string,Font> cache=new Dictionary<string,Font>();
  internal static Font Get(string family,float size,FontStyle style=FontStyle.Regular,GraphicsUnit unit=GraphicsUnit.Point) {
   string key=family+"|"+size+"|"+(int)style+"|"+(int)unit; Font font;
   if(!cache.TryGetValue(key,out font)) { font=new Font(Family(family),size,style,unit); cache[key]=font; }
   return font;
  }
  internal static Font Get(FontFamily family,float size,FontStyle style) { return Get(family.Name,size,style); }
  internal static Font Get(FontFamily family,float size) { return Get(family.Name,size); }
  internal static Font Get(string family,float size,GraphicsUnit unit) { return Get(family,size,FontStyle.Regular,unit); }
  internal static Font Get(Font prototype,FontStyle style) { return Get(prototype.FontFamily.Name,prototype.Size,style,prototype.Unit); }
  // Dialog and card headings: bold Segoe UI, like the rest of the window.
  internal static Font Serif(float size) { return Get(Heading,size,FontStyle.Bold); }

  // The app uses Windows' own typeface, Segoe UI. Every window takes its families from here, so the typeface is
  // chosen in one place.
  internal static readonly FontFamily Ui=SystemFamily("Segoe UI",FontFamily.GenericSansSerif);
  internal static readonly FontFamily Semibold=SystemFamily("Segoe UI Semibold",Ui);
  internal static readonly FontFamily Heading=Ui;
  static FontFamily SystemFamily(string name,FontFamily fallback) { try { return new FontFamily(name); } catch(ArgumentException) { return fallback; } }
  // A family by name from the installed fonts; Segoe UI when it is missing.
  internal static FontFamily Family(string name) { return SystemFamily(name,Ui); }
 } // One UI-thread timer drives every animation: tweens that ease to a target and controls that loop (pulse, spin, shimmer).
 // With Windows' "Animation effects" off, tweens jump to their target and loops draw a still frame.
 static class Motion {
  [DllImport("user32.dll")] static extern bool SystemParametersInfo(int action,int param,out bool value,int ignored);
  const int GetClientAreaAnimation=0x1042;
  static readonly List<Tween> tweens=new List<Tween>();
  static readonly List<Control> loops=new List<Control>();
  static Timer timer;
  // Endless animations (spinners, steam, the flowing packets) repaint at this pace: every frame of the shared timer
  // (about 60 a second) whenever the window can be seen, focused or not, and none while it is minimized or hidden.
  // Tweens always run at full rate.
  internal const int Front=15, Stopped=Int32.MaxValue;
  static int pace=Front, lastLoop;
  internal static int Pace { get { return pace; } }
  internal static void SetPace(int interval) { if(pace==interval) return; pace=interval; if(pace!=Stopped && loops.Count>0) Ensure(); }
  // Tests may switch animations off to read final colors at once.
  internal static bool? Override=null;
  internal static bool Enabled {
   get {
    if(Override.HasValue) return Override.Value;
    if(SystemInformation.HighContrast || !SystemInformation.UIEffectsEnabled) return false;
    bool on; return !SystemParametersInfo(GetClientAreaAnimation,0,out on,0) || on;
   }
  }
  // Milliseconds since start; loops derive their phase from it so every control stays in step.
  // Negative between about 25 and 50 days of uptime: compare differences, and mask it before a modulo.
  internal static int Now { get { return Environment.TickCount; } }
  internal static float EaseOut(float t) { t=Math.Max(0,Math.Min(1,t)); float u=1-t; return 1-u*u*u; }
  internal static float EaseInOut(float t) { t=Math.Max(0,Math.Min(1,t)); return t<0.5f?4*t*t*t:1-(float)Math.Pow(-2*t+2,3)/2; }
  internal static Color Mix(Color a,Color b,float t) { t=Math.Max(0,Math.Min(1,t)); return Color.FromArgb((int)(a.A+(b.A-a.A)*t),(int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t)); }
  internal static void Loop(Control control,bool on) {
   if(on && Enabled) { if(!loops.Contains(control)) { loops.Add(control); Ensure(); } }
   else loops.Remove(control);
  }
  internal static void Add(Tween tween) { if(!tweens.Contains(tween)) tweens.Add(tween); Ensure(); }
  // A window that eases in when it first shows (like Windows 11's own windows), instead of appearing in one frame.
  // The window starts fully transparent and is opaque again, and no longer layered, once the fade ends.
  internal static void FadeIn(Form form,int milliseconds=170) {
   if(!Enabled || SystemInformation.HighContrast) return;
   form.Opacity=0;
   form.Shown+=delegate { Fade(form,milliseconds); };
  }
  // Menus ease in the same way each time they open. Hooked once per menu, however often its renderer is replaced.
  static readonly List<ToolStripDropDown> fadingMenus=new List<ToolStripDropDown>();
  internal static void FadeMenu(ToolStripDropDown menu) {
   if(menu==null || fadingMenus.Contains(menu)) return; fadingMenus.Add(menu);
   menu.Disposed+=delegate { fadingMenus.Remove(menu); };
   menu.Opening+=delegate { if(Enabled && !SystemInformation.HighContrast) menu.Opacity=0.01; };
   menu.Opened+=delegate {
    if(menu.Opacity>=1) return;
    int start=Now; var clock=new Timer { Interval=15 };
    clock.Tick+=delegate { if(menu.IsDisposed || !menu.Visible) { clock.Dispose(); if(!menu.IsDisposed) menu.Opacity=1; return; } float t=Math.Min(1,(Now-start)/120f); menu.Opacity=t>=1?1:0.01+0.99*EaseOut(t); if(t>=1) clock.Dispose(); };
    clock.Start();
   };
  }
  internal static void Fade(Form form,int milliseconds=170) {
   if(!Enabled) { if(form.Opacity<1) form.Opacity=1; return; }
   int start=Now; var clock=new Timer { Interval=15 };
   form.Opacity=Math.Min(form.Opacity,0.01);
   clock.Tick+=delegate {
    if(form.IsDisposed) { clock.Dispose(); return; }
    float t=Math.Min(1,(Now-start)/(float)milliseconds);
    if(t>=1) { clock.Dispose(); form.Opacity=1; return; }
    form.Opacity=0.01+0.99*EaseOut(t);
   };
   clock.Start();
  }
  static void Ensure() {
   if(timer==null) { timer=new Timer { Interval=15 }; timer.Tick+=delegate { Frame(); }; }
   if(!timer.Enabled) timer.Start();
  }
  static void Frame() {
   for(int i=tweens.Count-1;i>=0;i--) { var tween=tweens[i]; if(!tween.Step()) tweens.RemoveAt(i); }
   if(pace!=Stopped && unchecked((uint)(Now-lastLoop))>=(uint)pace) {
    lastLoop=Now;
    for(int i=loops.Count-1;i>=0;i--) {
     var control=loops[i];
     if(control.IsDisposed) { loops.RemoveAt(i); continue; }
     if(control.Visible && control.IsHandleCreated) control.Invalidate();
    }
   }
   // Nothing to ease and the loops are paused or gone: let the timer sleep until something asks for frames again.
   if(tweens.Count==0 && (loops.Count==0 || pace==Stopped)) timer.Stop();
  }
 }
 // A number that eases from where it is to a target and repaints its owner on each frame.
 sealed class Tween {
  readonly Control owner;
  float from,to,value; int start,duration;
  internal Tween(Control owner,float initial) { this.owner=owner; value=to=from=initial; }
  internal float Value { get { return value; } }
  internal float Target { get { return to; } }
  internal void To(float target,int milliseconds) {
   if(target==to) return;
   from=value; to=target; start=Motion.Now; duration=milliseconds;
   if(!Motion.Enabled || milliseconds<=0) { value=to; Repaint(); return; }
   Motion.Add(this);
  }
  internal void Jump(float target) { from=to=value=target; Repaint(); }
  internal bool Step() {
   if(owner.IsDisposed) return false;
   float t=(Motion.Now-start)/(float)Math.Max(1,duration);
   value=t>=1?to:from+(to-from)*Motion.EaseOut(t);
   Repaint(); return t<1;
  }
  void Repaint() { if(!owner.IsDisposed && owner.IsHandleCreated) owner.Invalidate(); }
 }
 // The short line under a picker. A new text fades in while it rises a few pixels into place, so a change of profile
 // or DNS is noticed without anything jumping. Accent marks a line that asks for something (a choice not applied yet).
 sealed class HintLabel : Label {
  readonly Tween show;
  bool accent; internal Color AccentColor=Color.Empty;
  internal bool Accent { get { return accent; } set { if(accent==value) return; accent=value; Invalidate(); } }
  public HintLabel() { SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.SupportsTransparentBackColor,true); show=new Tween(this,1); UseMnemonic=false; }
  protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); if(Text.Length>0) { show.Jump(0); show.To(1,320); } }
  Color Host() { for(Control c=this;c!=null;c=c.Parent) if(c.BackColor.A==255) return c.BackColor; return SystemColors.Control; }
  protected override void OnPaint(PaintEventArgs e) {
   if(Text.Length==0) return;
   float t=show.Value; Color ink=accent && AccentColor!=Color.Empty?AccentColor:ForeColor;
   var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
   int lift=(int)Math.Round((1-t)*5), dot=accent?7:0, x=Padding.Left;
   Color shown=Motion.Mix(Host(),ink,t);
   if(dot>0) using(var brush=new SolidBrush(shown)) g.FillEllipse(brush,x+1,(Height-dot)/2+lift,dot,dot);
   var bounds=new Rectangle(x+(dot>0?dot+7:0),lift,Math.Max(1,Width-x-(dot>0?dot+7:0)),Height);
   var align=TextAlign; var vertical=align==ContentAlignment.TopLeft || align==ContentAlignment.TopCenter || align==ContentAlignment.TopRight?TextFormatFlags.Top:align==ContentAlignment.BottomLeft || align==ContentAlignment.BottomCenter || align==ContentAlignment.BottomRight?TextFormatFlags.Bottom:TextFormatFlags.VerticalCenter;
   if(Wrap) {
    // A line too long for its width breaks onto a second one; the block stays centered on the label's height.
    var flags=TextFormatFlags.Left|TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix;
    int height=Math.Min(Height,TextRenderer.MeasureText(g,Text,Font,new Size(bounds.Width,Int32.MaxValue),flags).Height);
    TextRenderer.DrawText(g,Text,Font,new Rectangle(bounds.X,(Height-height)/2+lift,bounds.Width,height),shown,flags|TextFormatFlags.Top|TextFormatFlags.EndEllipsis);
    return;
   }
   TextRenderer.DrawText(g,Text,Font,bounds,shown,TextFormatFlags.Left|vertical|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
  }
  // Lets a long text take a second line instead of being cut short.
  internal bool Wrap;
 }
 // Standard square checkboxes, colored by the app rather than Windows' accent.
 // The settings check box in the app's style: a rounded square that fills with the accent color, a tick that draws
 // itself in, and a soft tint under the mouse. It stays a CheckBox, so Checked, CheckedChanged and keys are unchanged.
 sealed class ThemeCheckBox : CheckBox {
  internal Color Accent,Tick,Edge,Muted;
  readonly Tween mark,hover;
  public ThemeCheckBox() { UseVisualStyleBackColor=false; SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true); Cursor=Cursors.Hand; mark=new Tween(this,0); hover=new Tween(this,0); }
  protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(BackColor); }
  protected override void OnMouseEnter(EventArgs e) { hover.To(1,140); base.OnMouseEnter(e); }
  protected override void OnMouseLeave(EventArgs e) { hover.To(0,200); base.OnMouseLeave(e); }
  protected override void OnCheckedChanged(EventArgs e) { mark.To(Checked?1:0,Checked?260:140); base.OnCheckedChanged(e); }
  protected override void OnHandleCreated(EventArgs e) { mark.Jump(Checked?1:0); base.OnHandleCreated(e); }
  protected override void OnPaint(PaintEventArgs e) {
   // Native CheckBox background painting can leave an uninitialized buffer
   // when visual styles and custom painting are mixed. Always paint the row.
   var g=e.Graphics; g.Clear(BackColor);
   if(SystemInformation.HighContrast) { base.OnPaint(e); return; }
   if(mark.Target!=(Checked?1:0)) mark.Jump(Checked?1:0);
   float t=mark.Value, lift=Enabled?hover.Value:0;
   int side=Math.Max(16,(int)Math.Round(Font.Height*0.95)), top=(Height-side)/2;
   var box=new RectangleF(1.5f,top+0.5f,side-1,side-1);
   g.SmoothingMode=SmoothingMode.AntiAlias;
   Color on=Enabled?Accent:Edge, off=Motion.Mix(BackColor,Accent,lift*0.14f);
   using(var path=SoftButton.RoundF(box,side*0.42f)) {
    using(var fill=new SolidBrush(Motion.Mix(off,on,Math.Min(1,t*1.6f)))) g.FillPath(fill,path);
    using(var pen=new Pen(Motion.Mix(Enabled?Motion.Mix(Muted,Accent,lift):Edge,on,t),1.4f)) g.DrawPath(pen,path);
   }
   if(t>0.01f) {
    // The tick is drawn along its length as the box fills.
    var a=new PointF(box.Left+side*0.24f,top+side*0.52f); var b=new PointF(box.Left+side*0.43f,top+side*0.70f); var c=new PointF(box.Left+side*0.76f,top+side*0.32f);
    float first=Math.Min(1,t*2.2f), second=Math.Max(0,Math.Min(1,(t-0.4f)/0.6f));
    using(var pen=new Pen(Enabled?Tick:Muted,2f) { StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round }) {
     var mid=new PointF(a.X+(b.X-a.X)*first,a.Y+(b.Y-a.Y)*first); g.DrawLine(pen,a,mid);
     if(second>0) g.DrawLine(pen,b,new PointF(b.X+(c.X-b.X)*second,b.Y+(c.Y-b.Y)*second));
    }
   }
   var text=new Rectangle(side+10,0,Math.Max(1,Width-side-10),Height);
   TextRenderer.DrawText(g,Text,Font,text,Enabled?ForeColor:Muted,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
   if(Focused && ShowFocusCues) using(var focus=new Pen(Accent) { DashStyle=DashStyle.Dot }) g.DrawRectangle(focus,text.X-3,2,Math.Min(text.Width,TextRenderer.MeasureText(Text,Font).Width+6),Height-5);
  }
 }
 // The large status line with a live mark before it: a green shield with packets flowing through while running, a spinning ring while
 // starting or switching, an amber shield during a break and a grey one when stopped.
 sealed class StatusLabel : Label {
  internal enum Mark { None, Stopped, Running, Busy, Paused }
  // How much larger than the 30 px base the mark is drawn (the status card uses a bigger one); the text moves aside with it.
  float markScale=1f;
  internal float MarkScale { get { return markScale; } set { markScale=Math.Max(1f,value); Padding=new Padding((int)Math.Round(54*markScale),0,0,0); Invalidate(); } }
  Mark mark=Mark.None;
  readonly Tween appear;
  internal static readonly Color Green=Color.FromArgb(31,153,92),Amber=Color.FromArgb(214,148,30),Grey=Color.FromArgb(128,140,160);
  // The color the mark had before the last change; the new one blends in from it while a ring spreads out and fades.
  Color previous=Grey;
  readonly Tween blend,ripple;
  public StatusLabel() { SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.SupportsTransparentBackColor,true); appear=new Tween(this,1); blend=new Tween(this,1); ripple=new Tween(this,1); Padding=new Padding(54,0,0,0); }
  static Color ColorOf(Mark m) { return m==Mark.Running?Green:m==Mark.Paused?Amber:m==Mark.Busy?AppPalette.Accent:Grey; }
  internal Mark State {
   get { return mark; }
   set {
    if(value==mark) return;
    bool first=mark==Mark.None;
    previous=first?ColorOf(value):Motion.Mix(previous,ColorOf(mark),blend.Value); mark=value;
    // A new state pops in: the mark grows from small with a light overshoot, its color crossfades and a ring spreads.
    if(!first) { appear.Jump(0.35f); appear.To(1,420); blend.Jump(0); blend.To(1,380); if(value!=Mark.Busy) { ripple.Jump(0); ripple.To(1,700); } }
    Motion.Loop(this,mark==Mark.Running || mark==Mark.Busy); Invalidate();
   }
  }
  protected override void OnVisibleChanged(EventArgs e) { Motion.Loop(this,Visible && (mark==Mark.Running || mark==Mark.Busy)); base.OnVisibleChanged(e); }
  protected override void OnPaint(PaintEventArgs e) {
   base.OnPaint(e);
   if(mark==Mark.None) return;
   var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
   // The mark is drawn at 100 % and grows with the status text on a scaled screen (its line is 27 px at 100 %).
   float grow=Math.Max(1f,Font.Height/27f)*markScale;
   if(grow>1.01f) { g.TranslateTransform(0,Height/2f); g.ScaleTransform(grow,grow); g.TranslateTransform(0,-Height/2f); }
   float cx=23, cy=Height/2f, pop=appear.Value;
   // Overshoot: 0.35 → about 1.12 → 1, so the mark settles instead of stopping dead.
   float scale=pop>=1?1:(float)(pop+Math.Sin(Math.PI*pop)*0.25);
   bool still=!Motion.Enabled;
   Color color=Motion.Mix(previous,ColorOf(mark),blend.Value);
   if(SystemInformation.HighContrast) color=ForeColor;
   // The ring that spreads from the mark after a change and fades as it grows.
   float wave=ripple.Value;
   if(wave<1 && !SystemInformation.HighContrast) { float r=20+wave*3; using(var ring=new Pen(Color.FromArgb((int)(120*(1-wave)),color),2f)) g.DrawEllipse(ring,cx-r,cy-r,r*2,r*2); }
   if(mark==Mark.Busy) {
    float angle=still?0:(Motion.Now%900)/900f*360;
    float sweep=still?270:200+(float)Math.Sin(Motion.Now/300.0)*60;
    using(var track=new Pen(Color.FromArgb(50,color),2.6f)) g.DrawEllipse(track,cx-11*scale,cy-11*scale,22*scale,22*scale);
    using(var pen=new Pen(color,2.6f) { StartCap=LineCap.Round,EndCap=LineCap.Round }) g.DrawArc(pen,cx-11*scale,cy-11*scale,22*scale,22*scale,angle,sweep);
    return;
   }
   // The app's shield; while running, packets flow through it from left to right.
   float h=30*scale;
   // A soft halo in the state color sits behind the shield.
   using(var halo=new SolidBrush(Color.FromArgb(SystemInformation.HighContrast?0:38,color))) g.FillEllipse(halo,cx-21*scale,cy-21*scale,42*scale,42*scale);
   using(var shield=Shield(cx,cy,h)) {
    using(var brush=new SolidBrush(color)) g.FillPath(brush,shield);
    float left=cx-h*24/56f, right=cx+h*24/56f;
    if(mark==Mark.Running) {
     int count=still?2:3;
     for(int i=0;i<count;i++) {
      // Each packet crosses the mark in 1.5 s; three of them a third apart keep the flow steady.
      float phase=still?(i+1)/3f:(((Motion.Now&Int32.MaxValue)%1500+i*500)%1500)/1500f;
      float x=1+phase*(cx*2-2), fade=Math.Min(1,Math.Min(phase,1-phase)*5);
      Color dot=x>left+1 && x<right-1?Color.White:color;
      using(var b=new SolidBrush(Color.FromArgb((int)(255*fade),dot))) g.FillEllipse(b,x-2.8f,cy-2.8f,5.6f,5.6f);
     }
    } else using(var line=new Pen(Color.FromArgb(220,Color.White),2.6f) { StartCap=LineCap.Round,EndCap=LineCap.Round }) {
     // Stopped and paused: the road through the shield is cut in the middle.
     g.DrawLine(line,left+3,cy,cx-2.5f,cy); g.DrawLine(line,cx+2.5f,cy,right-3,cy);
    }
   }
  }
  static GraphicsPath Shield(float cx,float cy,float height) {
   // The icon's 64-unit shield (x 8..56, y 4..60), scaled to the given height and centered.
   float s=height/56f, ox=cx-32*s, oy=cy-32*s;
   Func<float,float,PointF> p=(x,y)=>new PointF(ox+x*s,oy+y*s);
   var path=new GraphicsPath();
   path.AddLine(p(32,4),p(56,12)); path.AddLine(p(56,12),p(56,30));
   path.AddBezier(p(56,30),p(56,45),p(46,55),p(32,60)); path.AddBezier(p(32,60),p(18,55),p(8,45),p(8,30));
   path.AddLine(p(8,30),p(8,12)); path.CloseFigure(); return path;
  }
 }
 // The engine's controls as one drawn control: a labeled break button ("Mola ver" with an arrow) on the left and the
 // accent-colored main button (Başlat / Durdur / Devam et) filling the rest, so the pair lays out and themes as one.
 sealed class SessionPill : Control {
  internal enum Mode { Stopped, Running, Paused }
  internal Color Host,Frame,Edge,Ink,Muted,Accent,AccentInk;
  internal event Action PrimaryClick,BreakClick;
  internal event Action<int> HoverChanged;
  internal string BreakText="";
  Mode mode=Mode.Stopped; bool busy,breakEnabled=true;
  int hot=-1,pressed=-1,focus=1;
  Color fromFill,toFill,fromInk,toInk;
  readonly Tween fade,hoverBreak,hoverMain,sink;
  public SessionPill() {
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
   TabStop=true; Cursor=Cursors.Hand; AccessibleRole=AccessibleRole.PushButton;
   fade=new Tween(this,1); hoverBreak=new Tween(this,0); hoverMain=new Tween(this,0); sink=new Tween(this,0);
  }
  internal Mode State { get { return mode; } set { if(mode==value) return; mode=value; Recolor(true); Loop(); } }
  internal bool Busy { get { return busy; } set { if(busy==value) return; busy=value; Loop(); Invalidate(); } }
  internal bool BreakEnabled { get { return breakEnabled; } set { if(breakEnabled==value) return; breakEnabled=value; Loop(); Invalidate(); } }
  // Colors of the main part for the current state; a state change crossfades to them.
  // The main part keeps the accent color in every state, as in the old window: only its label changes.
  void Targets(out Color fill,out Color ink) {
   if(SystemInformation.HighContrast) { fill=Ink; ink=Frame; return; }
   fill=Accent; ink=AccentInk;
  }
  internal void Recolor(bool animate) {
   Color fill,ink; Targets(out fill,out ink);
   if(animate && Motion.Enabled && IsHandleCreated) { fromFill=CurrentFill; fromInk=CurrentInk; toFill=fill; toInk=ink; fade.Jump(0); fade.To(1,320); }
   else { fromFill=toFill=fill; fromInk=toInk=ink; fade.Jump(1); }
   Invalidate();
  }
  // New theme colors without restarting a state crossfade that is still running.
  internal void Retheme() { Color fill,ink; Targets(out fill,out ink); toFill=fill; toInk=ink; if(fade.Value>=1) { fromFill=fill; fromInk=ink; } Invalidate(); }
  Color CurrentFill { get { return Motion.Mix(fromFill,toFill,fade.Value); } }
  Color CurrentInk { get { return Motion.Mix(fromInk,toInk,fade.Value); } }
  // Only the spinner needs frames; everything else is driven by tweens.
  void Loop() { Motion.Loop(this,Visible && busy); }
  int Pad { get { return 1; } }
  // The break part is a labeled button ("Mola ver ▾") sized to its text; the main part fills the rest.
  Rectangle BreakRect { get { int h=Height-Pad*2, w=TextRenderer.MeasureText(BreakText,Font).Width+42; return new Rectangle(Pad,Pad,Math.Max(96,Math.Min(Width/2,w)),h); } }
  Rectangle MainRect { get { var b=BreakRect; return new Rectangle(b.Right+8,Pad,Width-b.Right-8-Pad,Height-Pad*2); } }
  int PartAt(Point p) { if(BreakRect.Contains(p)) return 0; if(MainRect.Contains(p)) return 1; return -1; }
  bool PartEnabled(int part) { return Enabled && (part==1 || breakEnabled); }
  protected override void OnMouseMove(MouseEventArgs e) { int part=PartAt(e.Location); if(part!=hot) { hot=part; hoverBreak.To(hot==0 && PartEnabled(0)?1:0,150); hoverMain.To(hot==1 && PartEnabled(1)?1:0,150); Cursor=hot>=0 && PartEnabled(hot)?Cursors.Hand:Cursors.Default; Loop(); if(HoverChanged!=null) HoverChanged(hot); } base.OnMouseMove(e); }
  protected override void OnMouseLeave(EventArgs e) { hot=-1; pressed=-1; hoverBreak.To(0,200); hoverMain.To(0,200); sink.To(0,160); Loop(); if(HoverChanged!=null) HoverChanged(-1); base.OnMouseLeave(e); }
  protected override void OnMouseDown(MouseEventArgs e) { if(e.Button==MouseButtons.Left) { pressed=PartAt(e.Location); if(pressed>=0 && PartEnabled(pressed)) { focus=pressed; sink.To(1,70); Focus(); } else pressed=-1; } base.OnMouseDown(e); }
  protected override void OnMouseUp(MouseEventArgs e) { int part=pressed; pressed=-1; sink.To(0,180); if(part>=0 && part==PartAt(e.Location)) Activate(part); base.OnMouseUp(e); }
  void Activate(int part) {
   if(!PartEnabled(part)) return;
   if(part==1) { if(PrimaryClick!=null) PrimaryClick(); }
   else if(BreakClick!=null) BreakClick();
  }
  // Keyboard: Left/Right pick the part, Enter or Space presses it.
  protected override bool IsInputKey(Keys keyData) { return keyData==Keys.Left || keyData==Keys.Right || base.IsInputKey(keyData); }
  protected override void OnKeyDown(KeyEventArgs e) {
   if(e.KeyCode==Keys.Left) { focus=0; Invalidate(); e.Handled=true; }
   else if(e.KeyCode==Keys.Right) { focus=1; Invalidate(); e.Handled=true; }
   else if(e.KeyCode==Keys.Space || e.KeyCode==Keys.Enter) { Activate(focus); e.Handled=true; }
   base.OnKeyDown(e);
  }
  protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
  protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
  protected override void OnEnabledChanged(EventArgs e) { Loop(); Invalidate(); base.OnEnabledChanged(e); }
  protected override void OnVisibleChanged(EventArgs e) { Loop(); base.OnVisibleChanged(e); }
  protected override void OnHandleCreated(EventArgs e) { Recolor(false); base.OnHandleCreated(e); }
  protected override void OnHandleDestroyed(EventArgs e) { Motion.Loop(this,false); base.OnHandleDestroyed(e); }
  protected override void OnTextChanged(EventArgs e) { AccessibleName=Text; Invalidate(); base.OnTextChanged(e); }
  protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Host); }
  protected override void OnPaint(PaintEventArgs e) {
   var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; g.PixelOffsetMode=PixelOffsetMode.HighQuality;
   if(Width<80 || Height<20) return;
   float press=sink.Value; const float corner=16;
   // Break part: a quiet outlined button with its label and a small arrow, tinted under the mouse.
   var br=BreakRect; float hb=hoverBreak.Value; bool breakOn=PartEnabled(0);
   // Unavailable (stopped or busy), the break button fades into the card: no fill, a faint edge and a dim label.
   Color breakFill=breakOn?Motion.Mix(Host,Ink,(SystemInformation.HighContrast?0:0.05f)+0.07f*hb):Host;
   Color breakEdge=breakOn?Edge:Motion.Mix(Edge,Host,0.5f);
   using(var path=SoftButton.RoundF(Inset(br,pressed==0?press:0),corner)) using(var b=new SolidBrush(breakFill)) using(var pen=new Pen(breakEdge)) { g.FillPath(b,path); g.DrawPath(pen,path); }
   Color breakInk=breakOn?Ink:Motion.Mix(Muted,Host,SystemInformation.HighContrast?0:0.4f);
   int arrowSpace=16, labelWidth=TextRenderer.MeasureText(BreakText,Font).Width, lx=br.X+Math.Max(10,(br.Width-labelWidth-arrowSpace)/2);
   TextRenderer.DrawText(g,BreakText,Font,new Rectangle(lx,br.Y,Math.Max(1,br.Right-lx-arrowSpace-6),br.Height),breakInk,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
   float ax=Math.Min(br.Right-14,lx+labelWidth+6), ay=br.Y+br.Height/2f;
   using(var pen=new Pen(breakInk,1.7f) { StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round }) g.DrawLines(pen,new[]{new PointF(ax,ay-2),new PointF(ax+4,ay+2),new PointF(ax+8,ay-2)});
   // Main part: the accent color, lifted a little on hover, sunk while pressed; a spinner while busy.
   var mr=MainRect; Color fill=CurrentFill, ink=CurrentInk;
   if(!Enabled) { fill=Motion.Mix(fill,Host,0.45f); ink=Motion.Mix(ink,Host,0.45f); }
   fill=Motion.Mix(fill,Color.White,hoverMain.Value*0.10f);
   using(var path=SoftButton.RoundF(Inset(mr,pressed==1?press:0),corner)) using(var b=new SolidBrush(fill)) { g.FillPath(b,path); }
   int textWidth=TextRenderer.MeasureText(Text,Font).Width, spin=busy?26:0, x=mr.X+Math.Max(10,(mr.Width-textWidth-spin)/2), y=mr.Y+(mr.Height-18)/2;
   if(busy) using(var pen=new Pen(ink,2f) { StartCap=LineCap.Round,EndCap=LineCap.Round }) { float a=Motion.Enabled?(Motion.Now%900)/900f*360:0; using(var track=new Pen(Color.FromArgb(60,ink),2f)) g.DrawEllipse(track,x+1,y+1,16,16); g.DrawArc(pen,x+1,y+1,16,16,a,110); }
   TextRenderer.DrawText(g,Text,Font,new Rectangle(x+spin,mr.Y,Math.Max(1,mr.Right-x-spin-8),mr.Height),ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
   if(Focused && ShowFocusCues) using(var dot=new Pen(Ink) { DashStyle=DashStyle.Dot }) g.DrawRectangle(dot,Rectangle.Inflate(focus==0?br:mr,-4,-4));
  }
  static RectangleF Inset(Rectangle r,float press) { float i=press*1.5f; return new RectangleF(r.X+i,r.Y+i,r.Width-i*2,r.Height-i*2); }
 }
 // A click-through layered window that holds a picture over part of the screen. Frames are drawn straight into one
 // top-down 32-bit DIB that stays selected in a memory DC for the overlay's life, so a frame allocates nothing and is
 // handed to the window as is.
 class Overlay : Form {
  [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd,IntPtr hdc,uint flags);
  [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr hdcDst,ref POINT dst,ref SIZE size,IntPtr hdcSrc,ref POINT src,int key,ref BLENDFUNCTION blend,int flags);
  [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
  [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
  [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc,IntPtr obj);
  [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
  [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc,ref BITMAPINFOHEADER info,uint usage,out IntPtr bits,IntPtr section,uint offset);
  [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public int Size,Width,Height; public short Planes,BitCount; public int Compression,SizeImage,XPels,YPels,ClrUsed,ClrImportant; }
  [StructLayout(LayoutKind.Sequential)] struct POINT { public int X,Y; }
  [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W,H; }
  [StructLayout(LayoutKind.Sequential,Pack=1)] struct BLENDFUNCTION { public byte Op,Flags,Alpha,Format; }
  readonly IntPtr memory,surface,previous; readonly bool topmost; bool released;
  protected readonly Bitmap Frame;
  protected Overlay(Rectangle screen,bool topmost) {
   this.topmost=topmost; int width=screen.Width, height=screen.Height;
   var header=new BITMAPINFOHEADER { Size=Marshal.SizeOf(typeof(BITMAPINFOHEADER)),Width=width,Height=-height,Planes=1,BitCount=32 };
   IntPtr bits=IntPtr.Zero; memory=CreateCompatibleDC(IntPtr.Zero); surface=memory==IntPtr.Zero?IntPtr.Zero:CreateDIBSection(memory,ref header,0,out bits,IntPtr.Zero,0);
   if(surface==IntPtr.Zero) { if(memory!=IntPtr.Zero) DeleteDC(memory); released=true; throw new InvalidOperationException("DIB"); }
   previous=SelectObject(memory,surface);
   Frame=new Bitmap(width,height,width*4,System.Drawing.Imaging.PixelFormat.Format32bppPArgb,bits);
   FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; StartPosition=FormStartPosition.Manual; Bounds=screen;
  }
  // LAYERED, TRANSPARENT (clicks go through), TOOLWINDOW, NOACTIVATE and, for a hand-over between processes, TOPMOST.
  protected override CreateParams CreateParams { get { var p=base.CreateParams; p.ExStyle|=0x80000|0x20|0x80|0x8000000|(topmost?0x8:0); return p; } }
  protected override bool ShowWithoutActivation { get { return true; } }
  // Shows the frame as it is now, at the given overall opacity.
  protected void Push(byte alpha) {
   if(IsDisposed || !IsHandleCreated || released) return;
   var size=new SIZE { W=Frame.Width,H=Frame.Height }; var source=new POINT(); var target=new POINT { X=Left,Y=Top };
   var blend=new BLENDFUNCTION { Op=0,Flags=0,Alpha=alpha,Format=1 }; // AC_SRC_OVER, AC_SRC_ALPHA
   UpdateLayeredWindow(Handle,IntPtr.Zero,ref target,ref size,memory,ref source,0,ref blend,2); // ULW_ALPHA
  }
  // The window's client area as it looks now, drawn by the window itself so menus or other windows on top of it are
  // not in the picture.
  internal static Bitmap Snapshot(Form owner) {
   var client=owner.RectangleToScreen(owner.ClientRectangle); var bounds=owner.Bounds;
   using(var whole=new Bitmap(bounds.Width,bounds.Height,System.Drawing.Imaging.PixelFormat.Format32bppArgb)) {
    bool ok;
    using(var g=Graphics.FromImage(whole)) { IntPtr dc=g.GetHdc(); try { ok=PrintWindow(owner.Handle,dc,2); } finally { g.ReleaseHdc(dc); } } // PW_RENDERFULLCONTENT
    var shot=new Bitmap(client.Width,client.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
    using(var g=Graphics.FromImage(shot)) {
     if(ok) g.DrawImage(whole,new Rectangle(0,0,client.Width,client.Height),new Rectangle(client.X-bounds.X,client.Y-bounds.Y,client.Width,client.Height),GraphicsUnit.Pixel);
     else g.CopyFromScreen(client.Location,Point.Empty,client.Size);
    }
    return shot;
   }
  }
  internal static bool CanAnimate(Form owner) { return Motion.Enabled && owner.Visible && owner.IsHandleCreated && owner.WindowState!=FormWindowState.Minimized && owner.ClientSize.Width>0 && owner.ClientSize.Height>0; }
  protected override void Dispose(bool disposing) {
   if(disposing && !released) { released=true; Frame.Dispose(); SelectObject(memory,previous); DeleteObject(surface); DeleteDC(memory); }
   base.Dispose(disposing);
  }
 }
 // A theme or language change as a circular reveal: the old look is held over the client area, and a circle of the
 // new look grows out of the button that was used until it fills the window, with a soft glow in the accent color
 // riding its edge. Without animations the change simply happens.
 sealed class ThemeReveal : Overlay {
  const int Duration=620;
  // How far past the circle's edge a frame repaints: covers the widest glow ring and its anti-aliased rim.
  const float Pad=14;
  Form host; readonly Bitmap snapshot; readonly TextureBrush paint; readonly PointF origin; readonly float reach;
  Color glow=Color.Empty; Timer clock; int start; bool done; float lastRadius=-1;
  // Runs apply (which repaints the window in the new theme) behind the reveal; glow gives the new accent once applied.
  internal static void Run(Form owner,Point origin,Action apply,Func<Color> glow) {
   ThemeReveal reveal=null;
   if(CanAnimate(owner)) {
    Bitmap shot=null;
    try { shot=Snapshot(owner); reveal=new ThemeReveal(owner,shot,origin); reveal.Cover(); }
    catch(Exception) { if(reveal!=null) reveal.Dispose(); else if(shot!=null) shot.Dispose(); reveal=null; }
   }
   try { apply(); }
   finally { if(reveal!=null) { try { reveal.glow=glow(); } catch(Exception) {} reveal.Animate(); } }
  }
  // A language change builds a new main window: the old one's look is held on top (topmost, since the new window comes
  // to the front when shown), build makes and shows the new window in the same place, and the circle reveals it.
  internal static Form Swap(Form old,Point origin,Func<Form> build,Color glow) {
   ThemeReveal reveal=null;
   if(CanAnimate(old)) {
    Bitmap shot=null;
    try { shot=Snapshot(old); reveal=new ThemeReveal(old,shot,origin,true); reveal.CreateHandle(); reveal.Draw(0); reveal.Show(); }
    catch(Exception) { if(reveal!=null) reveal.Dispose(); else if(shot!=null) shot.Dispose(); reveal=null; }
   }
   Form next=null;
   try { next=build(); }
   finally {
    if(reveal!=null) {
     if(next==null) reveal.Dispose();
     else { reveal.host=next; next.Move+=reveal.Stop; next.Resize+=reveal.Stop; reveal.glow=glow; reveal.Animate(); }
    }
   }
   return next;
  }
  ThemeReveal(Form owner,Bitmap snapshot,Point origin,bool topmost=false) : base(owner.RectangleToScreen(owner.ClientRectangle),topmost) {
   host=owner; this.snapshot=snapshot; this.origin=origin; paint=new TextureBrush(snapshot);
   // Far enough to cover the corner furthest from where the circle starts.
   float w=snapshot.Width, h=snapshot.Height, dx=Math.Max(origin.X,w-origin.X), dy=Math.Max(origin.Y,h-origin.Y);
   reach=(float)Math.Sqrt(dx*dx+dy*dy)+24;
  }
  // The old look over the whole window, shown before the theme changes underneath.
  void Cover() { CreateHandle(); Draw(0); Show(host); host.Move+=Stop; host.Resize+=Stop; }
  void Animate() {
   start=Motion.Now; clock=new Timer { Interval=15 };
   clock.Tick+=delegate { if(done) return; float t=Math.Min(1,(Motion.Now-start)/(float)Duration); if(t>=1) { Finish(); return; } Draw(t); };
   clock.Start();
  }
  void Stop(object sender,EventArgs e) { Finish(); }
  void Finish() { if(done) return; done=true; host.Move-=Stop; host.Resize-=Stop; if(clock!=null) clock.Dispose(); Close(); Dispose(); }
  void Draw(float t) {
   float r=reach*Motion.EaseInOut(t);
   using(var g=Graphics.FromImage(Frame)) {
    g.SmoothingMode=SmoothingMode.AntiAlias; g.PixelOffsetMode=PixelOffsetMode.HighQuality;
    // After the first frame only the band the edge swept since the last one changes: inside it the window is already
    // clear, outside it the old picture is untouched.
    if(lastRadius>=0) using(var band=new GraphicsPath(FillMode.Alternate)) {
     float outer=r+Pad, inner=lastRadius-Pad;
     band.AddEllipse(origin.X-outer,origin.Y-outer,outer*2,outer*2);
     if(inner>0) band.AddEllipse(origin.X-inner,origin.Y-inner,inner*2,inner*2);
     g.SetClip(band);
    }
    g.Clear(Color.Transparent);
    // The old picture everywhere except inside the growing circle, where the new theme already shows.
    using(var path=new GraphicsPath(FillMode.Alternate)) {
     path.AddRectangle(new Rectangle(Point.Empty,Frame.Size));
     if(r>0.5f) path.AddEllipse(origin.X-r,origin.Y-r,r*2,r*2);
     g.FillPath(paint,path);
    }
    // A glow on the edge: a few widening rings that fade as the circle nears the corners.
    if(r>0.5f && !glow.IsEmpty) {
     float fade=1-Motion.EaseInOut(Math.Max(0,(t-0.55f)/0.45f));
     for(int i=3;i>=0;i--) {
      int alpha=(int)(fade*(i==0?200:70/i));
      if(alpha<=0) continue;
      using(var pen=new Pen(Color.FromArgb(alpha,glow),i==0?2.2f:2.2f+i*5)) g.DrawEllipse(pen,origin.X-r,origin.Y-r,r*2,r*2);
     }
    }
   }
   lastRadius=r; Push(255);
  }
  protected override void Dispose(bool disposing) { if(disposing) { paint.Dispose(); snapshot.Dispose(); } base.Dispose(disposing); }
 }
}
