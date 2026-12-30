// Forms on the screen: an Avalonia window shows each form's picture and passes the mouse, the keys and the desktop's
// window events back to it. Copyright 2026 Furkan (trfurkan), Apache License 2.0.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SkiaSharp;
using AC=Avalonia.Controls;
using Point=System.Drawing.Point;
using Size=System.Drawing.Size;

namespace System.Windows.Forms {
 public enum FormStartPosition { Manual,CenterScreen,WindowsDefaultLocation,WindowsDefaultBounds,CenterParent }
 public enum FormWindowState { Normal,Minimized,Maximized }
 public enum FormBorderStyle { None,FixedSingle,Fixed3D,FixedDialog,Sizable,FixedToolWindow,SizableToolWindow }
 public enum AutoScaleMode { None,Font,Dpi,Inherit }
 public enum CloseReason { None,WindowsShutDown,MdiFormClosing,UserClosing,TaskManagerClosing,FormOwnerClosing,ApplicationExitCall }
 public sealed class FormClosingEventArgs : CancelEventArgs { public CloseReason CloseReason { get; } public FormClosingEventArgs(CloseReason why,bool cancel) : base(cancel) { CloseReason=why; } }
 public sealed class FormClosedEventArgs : EventArgs { public CloseReason CloseReason { get; } public FormClosedEventArgs(CloseReason why) { CloseReason=why; } }
 public sealed class DpiChangedEventArgs : CancelEventArgs { public int DeviceDpiOld=>96; public int DeviceDpiNew=>96; }
 public delegate void FormClosingEventHandler(object sender,FormClosingEventArgs e);
 public delegate void FormClosedEventHandler(object sender,FormClosedEventArgs e);
 public delegate void DpiChangedEventHandler(object sender,DpiChangedEventArgs e);

 public class Form : ScrollableControl {
  internal static readonly List<Form> Open=new(); public static Form ActiveForm { get; private set; }
  internal readonly List<ToolStripDropDown> Popups=new(); internal Control Focus0,Captured; internal bool KeyboardUsed;
  FormWindow window; FormWindowState state; FormBorderStyle border=FormBorderStyle.Sizable; double opacity=1; bool taskbar=true,modal,closing,shown,topLevel=true; DialogResult result; DispatcherFrame frame; Rectangle restore; Form owner;
  public Form() { Margin=Padding.Empty; SetStyle(ControlStyles.Selectable,false); }
  protected override Size DefaultSize=>new(300,300);
  public Icon Icon { get; set; } public FormStartPosition StartPosition { get; set; }=FormStartPosition.WindowsDefaultLocation; public bool ControlBox { get; set; }=true; public bool MinimizeBox { get; set; }=true; public bool MaximizeBox { get; set; }=true; public bool ShowIcon { get; set; }=true; public bool KeyPreview { get; set; } public AutoScaleMode AutoScaleMode { get; set; }
  public IButtonControl AcceptButton { get; set; } public IButtonControl CancelButton { get; set; } public Form Owner { get=>owner; set=>owner=value; }
  public FormBorderStyle FormBorderStyle { get=>border; set { border=value; window?.Decorate(); } }
  public bool TopLevel { get=>topLevel; set=>topLevel=value; } public bool TopMost { get; set; }
  public bool ShowInTaskbar { get=>taskbar; set { taskbar=value; if(window!=null) window.ShowInTaskbar=value; } }
  public double Opacity { get=>opacity; set { opacity=Math.Max(0,Math.Min(1,value)); window?.Fade(opacity); } }
  public Rectangle RestoreBounds=>state==FormWindowState.Normal?Bounds:restore;
  public bool Modal=>modal; protected virtual bool ShowWithoutActivation=>false;
  // Windows' own sizes count the frame and the caption; here a form is what lies inside them.
  internal bool HasCaption=>topLevel && Parent==null && border!=FormBorderStyle.None && this is not GoodbyeTray.MainForm;
  internal bool Resizable=>border==FormBorderStyle.Sizable || border==FormBorderStyle.SizableToolWindow;
  internal override Size Floor { get { var m=base.Floor; return HasCaption?new Size(Math.Max(0,m.Width-16),Math.Max(0,m.Height-39)):m; } }
  internal override void LimitsChanged()=>window?.Limits();
  internal const int CaptionHeight=32; internal int Caption=>HasCaption?CaptionHeight:0; internal Color CaptionBack,CaptionInk;
  // Drawn over others by its own means (see Overlay): never gets a window.
  internal virtual bool Windowless=>false;
  public event EventHandler Load,Shown,Activated,Deactivate,ResizeBegin,ResizeEnd; public event FormClosingEventHandler FormClosing; public event FormClosedEventHandler FormClosed; public event DpiChangedEventHandler DpiChanged;
  protected virtual void OnLoad(EventArgs e)=>Load?.Invoke(this,e); protected virtual void OnShown(EventArgs e)=>Shown?.Invoke(this,e); protected virtual void OnActivated(EventArgs e)=>Activated?.Invoke(this,e); protected virtual void OnDeactivate(EventArgs e)=>Deactivate?.Invoke(this,e); protected virtual void OnFormClosing(FormClosingEventArgs e)=>FormClosing?.Invoke(this,e); protected virtual void OnFormClosed(FormClosedEventArgs e)=>FormClosed?.Invoke(this,e); protected virtual void OnResizeBegin(EventArgs e)=>ResizeBegin?.Invoke(this,e); protected virtual void OnResizeEnd(EventArgs e)=>ResizeEnd?.Invoke(this,e);
  protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); if(window!=null) { window.Title=Text; window.Redraw(); } }

  public FormWindowState WindowState {
   get=>state;
   set { if(state==value) return; if(state==FormWindowState.Normal) restore=Bounds; state=value; if(window!=null) window.Apply(value); OnResize(EventArgs.Empty); }
  }
  internal void StateFromDesktop(FormWindowState now) { if(now==state) return; if(state==FormWindowState.Normal) restore=Bounds; state=now; window?.Decorate(); OnResize(EventArgs.Empty); }
  internal void ResizedByDesktop(bool begin) { if(begin) OnResizeBegin(EventArgs.Empty); else OnResizeEnd(EventArgs.Empty); }
  internal void ActivatedByDesktop(bool on) { if(IsDisposed) return; if(on) { ActiveForm=this; OnActivated(EventArgs.Empty); } else { if(ActiveForm==this) ActiveForm=null; CloseMenus(ToolStripDropDownCloseReason.AppFocusChange); HideTip(); OnDeactivate(EventArgs.Empty); } window?.Redraw(); }
  protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); window?.SizeFromForm(); }
  protected override void OnMove(EventArgs e) { base.OnMove(e); window?.PlaceFromForm(); }

  internal override void SetVisible(bool on) {
   if(Windowless || !topLevel || Parent!=null) { base.SetVisible(on); return; }
   if(on) {
    if(!shown) { CreateAll(); OnLoad(EventArgs.Empty); PerformLayout(); }
    // A start in the tray asks for a minimized window and hides it once it has shown: such a window never appears.
    bool quiet=!shown && state==FormWindowState.Minimized;
    if(!quiet) Appear(); Open.Add(this); base.SetVisible(true);
    if(Focus0==null) Focusing(Next(null,1));
    if(!shown) { shown=true; Dispatcher.UIThread.Post(()=>{ if(IsDisposed) return; OnShown(EventArgs.Empty); if(quiet && Visible && window==null) Appear(); }); }
   } else { CloseMenus(ToolStripDropDownCloseReason.CloseCalled); HideTip(); window?.Hide(); Open.Remove(this); base.SetVisible(false); if(ActiveForm==this) ActiveForm=null; }
  }
  void Appear() {
   if(Application.Headless) return;
   if(window==null) {
    // A window that replaces another of its kind in the same place takes over that one's frame, so nothing flickers.
    var twin=StartPosition==FormStartPosition.Manual && this is GoodbyeTray.MainForm?Open.FirstOrDefault(f=>f!=this && f.GetType()==GetType() && f.window!=null):null;
    if(twin!=null) { window=twin.window; twin.window=null; window.Serve(this); return; }
    window=new FormWindow(); window.Serve(this);
   }
   window.Appear(owner?.window,modal,ShowWithoutActivation);
  }
  public void Show(IWin32Window parent) { owner=(parent as Control)?.Root() ?? FromHandle(parent?.Handle ?? IntPtr.Zero)?.Root(); Visible=true; }
  public DialogResult ShowDialog()=>ShowDialog(null);
  public DialogResult ShowDialog(IWin32Window parent) {
   owner=(parent as Control)?.Root() ?? ActiveForm; if(owner!=null && (!owner.Visible || owner==this)) owner=null;
   result=DialogResult.None; modal=true; frame=new DispatcherFrame(); Visible=true;
   if(!Application.Headless) Dispatcher.UIThread.PushFrame(frame);
   modal=false; if(Visible) Visible=false; return result;
  }
  public DialogResult DialogResult { get=>result; set { result=value; if(modal && value!=DialogResult.None) Shut(CloseReason.None); } }
  public void Close()=>Shut(CloseReason.UserClosing);
  // False when the form refused to close.
  internal bool Shut(CloseReason why) {
   if(closing || IsDisposed) return true; closing=true;
   try {
    var e=new FormClosingEventArgs(why,false); OnFormClosing(e); if(e.Cancel) { if(modal) result=DialogResult.None; return false; }
    if(modal) { if(result==DialogResult.None) result=DialogResult.Cancel; Visible=false; OnFormClosed(new(why)); frame.Continue=false; return true; }
    Visible=false; OnFormClosed(new(why)); Dispose(); return true;
   } finally { closing=false; }
  }
  internal AC.Window Frame0=>window; internal void Repaint()=>window?.Redraw(); public void Activate() { window?.Front(); }
  protected override void Dispose(bool disposing) { if(disposing && !IsDisposed) { if(Visible && topLevel && Parent==null) Visible=false; if(frame!=null) frame.Continue=false; var w=window; window=null; base.Dispose(true); w?.End(); return; } base.Dispose(disposing); }

  // ---- picture ----
  internal void Dirty()=>Dirty(ClientRectangle);
  internal void Dirty(Rectangle r)=>window?.Dirty(r);
  internal void PaintSoon()=>window?.Queue();
  internal void CursorChanged()=>window?.PickCursor();
  // The whole client area: the controls, then what floats over them.
  internal void PaintAll(SKCanvas canvas,Rectangle dirty,bool overlays=true) {
   PaintTree(canvas,dirty);
   foreach(var menu in Popups) {
    byte alpha=(byte)Math.Round(255*Math.Max(0,Math.Min(1,menu.Opacity))); var box=new SKRect(menu.Left,menu.Top,menu.Right,menu.Bottom);
    using var layer=new SKPaint { Color=new SKColor(255,255,255,alpha) }; canvas.SaveLayer(SKRect.Inflate(box,24,24),layer);
    using(var shade=new SKPaint { IsAntialias=true,Color=new SKColor(0,0,0,70),MaskFilter=SKMaskFilter.CreateBlur(SKBlurStyle.Normal,7) }) canvas.DrawRoundRect(new SKRect(box.Left+1,box.Top+4,box.Right-1,box.Bottom+4),8,8,shade);
    canvas.Translate(menu.Left,menu.Top); canvas.ClipRect(new SKRect(0,0,menu.Width,menu.Height)); if(menu.Region?.Path!=null) canvas.ClipPath(menu.Region.Path,SKClipOperation.Intersect,true);
    menu.PaintTree(canvas,menu.ClientRectangle); canvas.Restore();
   }
   if(overlays) foreach(var cover in GoodbyeTray.Overlay.Over(this)) cover.Paint(canvas);
   if(tip!=null) PaintTip(canvas);
  }
  internal static void CopyScreen(Graphics g,Rectangle from,Point to) { foreach(var f in Open) if(f.RectangleToScreen(f.ClientRectangle).IntersectsWith(from)) { g.Canvas.Save(); var zero=f.PointToScreen(Point.Empty); g.Canvas.Translate(to.X+zero.X-from.X,to.Y+zero.Y-from.Y); f.PaintTree(g.Canvas,f.ClientRectangle); g.Canvas.Restore(); } }

  // ---- tooltips ----
  string tip; Rectangle tipBox; DispatcherTimer tipClock; Point pointer;
  static Font TipFont=>GoodbyeTray.Fonts.Get("Segoe UI",9f);
  const TextFormatFlags TipFlags=TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding;
  internal void ShowTip(string text,Point at,int stay) {
   HideTip(); var size=TextRenderer.MeasureText(text,TipFont,new Size(360,0),TipFlags); int w=size.Width+18,h=size.Height+12;
   int x=Math.Max(4,Math.Min(at.X,Width-w-4)), y=at.Y+h>Height-4?Math.Max(4,at.Y-h-26):at.Y;
   tip=text; tipBox=new Rectangle(x,y,w,h); Dirty(Rectangle.Inflate(tipBox,12,12)); After(stay,HideTip);
  }
  void After(int wait,Action then) { tipClock?.Stop(); tipClock=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(Math.Max(1,wait)) }; var mine=tipClock; mine.Tick+=(_,_)=>{ mine.Stop(); if(!IsDisposed) then(); }; mine.Start(); }
  internal void HideTip() { tipClock?.Stop(); if(tip==null) return; tip=null; Dirty(Rectangle.Inflate(tipBox,12,12)); }
  internal void TipChanged(Control c) { if(c!=over) return; if(tip!=null) { var now=ToolTip.For(c); if(now.Text==null) HideTip(); else if(now.Text!=tip) ShowTip(now.Text,tipBox.Location,now.Stay); } else AskTip(); }
  void AskTip() { var t=over==null || pressed!=null?(null,0,0):ToolTip.For(over); if(t.Item1==null) { HideTip(); return; } var asked=over; After(t.Item2,()=>{ if(over==asked && pressed==null && Popups.Count==0) { var now=ToolTip.For(asked); if(now.Text!=null) ShowTip(now.Text,new Point(pointer.X,pointer.Y+22),now.Stay); } }); }
  void PaintTip(SKCanvas canvas) {
   bool dark=BackColor.GetBrightness()<0.5f; var r=new SKRect(tipBox.X+.5f,tipBox.Y+.5f,tipBox.Right-.5f,tipBox.Bottom-.5f);
   using(var shade=new SKPaint { IsAntialias=true,Color=new SKColor(0,0,0,60),MaskFilter=SKMaskFilter.CreateBlur(SKBlurStyle.Normal,4) }) canvas.DrawRoundRect(new SKRect(r.Left,r.Top+2,r.Right,r.Bottom+2),5,5,shade);
   using(var fill=new SKPaint { IsAntialias=true,Color=dark?new SKColor(43,43,43):new SKColor(249,249,249) }) canvas.DrawRoundRect(r,5,5,fill);
   using(var line=new SKPaint { IsAntialias=true,Style=SKPaintStyle.Stroke,Color=dark?new SKColor(28,28,28):new SKColor(204,204,204) }) canvas.DrawRoundRect(r,5,5,line);
   using var g=new Graphics(canvas); TextRenderer.DrawText(g,tip,TipFont,new Rectangle(tipBox.X+9,tipBox.Y+6,tipBox.Width-16,tipBox.Height-10),dark?Color.White:Color.FromArgb(40,40,40),TipFlags);
  }

  // ---- focus and keys ----
  internal void Focusing(Control next) {
   if(Focus0==next) { window?.FocusNative(next); return; } var old=Focus0; Focus0=next; if(old!=null && !old.IsDisposed) old.Got(false);
   window?.FocusNative(next); if(Focus0==next) next?.Got(true);
  }
  static void Walk(Control c,List<Control> list) { foreach(Control child in c.Controls) { if(!child.OwnVisible || !child.Enabled) continue; if(child.TabStop && child.CanFocus) list.Add(child); Walk(child,list); } }
  Control Next(Control from,int by) { var list=new List<Control>(); Walk(this,list); if(list.Count==0) return null; int at=list.IndexOf(from); return list[at<0?(by>0?0:list.Count-1):(at+by+list.Count)%list.Count]; }
  protected override bool ProcessDialogKey(Keys data) {
   if(Parent!=null) return base.ProcessDialogKey(data);
   switch(data) {
    case Keys.Tab: case Keys.Tab|Keys.Shift: KeyboardUsed=true; Focusing(Next(Focus0,data==Keys.Tab?1:-1)); Invalidate(); return true;
    case Keys.Enter: { var button=Focus0 as IButtonControl ?? AcceptButton; if(button==null) return false; button.PerformClick(); return true; }
    case Keys.Escape: if(CancelButton==null) return false; CancelButton.PerformClick(); return true;
   }
   return false;
  }
  internal bool KeyPressed(Keys data,bool down) {
   if(Popups.Count>0) {
    if(!down) return true; var menu=Popups[^1]; var hosted=menu.Items.Items.OfType<ToolStripControlHost>().FirstOrDefault()?.Control;
    switch(data) {
     case Keys.Escape: menu.Close(ToolStripDropDownCloseReason.Keyboard); return true;
     case Keys.Down when hosted==null: menu.Step(1); return true; case Keys.Up when hosted==null: menu.Step(-1); return true;
     case Keys.Enter or Keys.Space when hosted==null: menu.Press(menu.Current); return true;
    }
    if(hosted!=null) hosted.Key(data,true); return true;
   }
   if(down) HideTip(); var target=Focus0 ?? this; if(!target.Visible || !target.Enabled) target=this; return target.Key(data,down);
  }

  // ---- mouse ----
  Control over,pressed; ToolStripItem pressedItem; bool onMaximize;
  static Control Hit(Control c,Point p) {
   foreach(var child in c.Controls.Items) {
    if(!child.OwnVisible || !child.Bounds.Contains(p)) continue; if(!child.Enabled) return c;
    var inner=new Point(p.X-child.Left,p.Y-child.Top); var found=Hit(child,inner); if(found!=child) return found;
    if(child.Send(0x84,IntPtr.Zero,IntPtr.Zero)!=(IntPtr)(-1)) return child;
    return c; // lets the mouse through to what lies beneath
   }
   return c;
  }
  ToolStripDropDown MenuAt(Point p) { for(int i=Popups.Count-1;i>=0;i--) if(Popups[i].Bounds.Contains(p)) return Popups[i]; return null; }
  // Which part of the window the form says a point is: 1 its inside, 2 the caption, 9 maximize, 10-17 the edges.
  internal int PartAt(Point p) { if(Popups.Count>0 || Hit(this,p)!=this) return 1; var s=PointToScreen(p); return (int)Send(0x84,IntPtr.Zero,(IntPtr)(((s.Y&0xFFFF)<<16)|(s.X&0xFFFF))); }
  static Point In(Control c,Point p) { var zero=c.InRoot(Point.Empty); for(var t=c;t!=null;t=t.Parent) if(t.Parent==null && t is ToolStripDropDown d) zero.Offset(d.Location); return new Point(p.X-zero.X,p.Y-zero.Y); }
  static MouseEventArgs At(Control c,Point p,MouseButtons button,int clicks,int delta) { var at=In(c,p); return new MouseEventArgs(button,clicks,at.X,at.Y,delta); }
  void Hover(Control next) {
   if(next!=null && next.IsDisposed) next=null; if(next==over) return; var old=over; over=next;
   if(old!=null && !old.IsDisposed) old.Mouse(MouseKind.Leave,null); if(over!=null) over.Mouse(MouseKind.Enter,null); HideTip(); AskTip(); window?.PickCursor();
  }
  internal Cursor CursorNow=>(pressed ?? over)?.Cursor ?? Cursors.Default;
  internal void MouseMoved(Point p,MouseButtons held) {
   pointer=p; var target=Captured ?? pressed; if(target!=null && !target.IsDisposed) { target.Mouse(MouseKind.Move,At(target,p,held,0,0)); return; }
   var menu=MenuAt(p); if(menu!=null) { var item=menu.At(new Point(p.X-menu.Left,p.Y-menu.Top)); if(item is ToolStripControlHost) { var inside=Hit(menu,new Point(p.X-menu.Left,p.Y-menu.Top)); Hover(inside); inside.Mouse(MouseKind.Move,At(inside,p,held,0,0)); } else { Hover(menu); if(item!=null) menu.Select(item); } window?.PickCursor(); return; }
   if(Popups.Count>0) { Hover(null); return; }
   bool maximize=PartAt(p)==9; if(maximize!=onMaximize) { onMaximize=maximize; Send(maximize?0xA0:0x2A2,(IntPtr)(maximize?9:0),IntPtr.Zero); }
   var hit=Hit(this,p); Hover(hit); hit.Mouse(MouseKind.Move,At(hit,p,held,0,0)); window?.PickCursor();
  }
  internal void MouseLeft() { if(pressed!=null || Captured!=null) return; if(onMaximize) { onMaximize=false; Send(0x2A2,IntPtr.Zero,IntPtr.Zero); } Hover(null); HideTip(); }
  internal void MousePressed(Point p,MouseButtons button,int clicks) {
   KeyboardUsed=false; HideTip(); var menu=MenuAt(p);
   if(menu!=null) { var item=menu.At(new Point(p.X-menu.Left,p.Y-menu.Top)); if(item is not ToolStripControlHost) { pressedItem=item; return; } pressed=Hit(menu,new Point(p.X-menu.Left,p.Y-menu.Top)); pressed.Mouse(MouseKind.Down,At(pressed,p,button,clicks,0)); return; }
   if(Popups.Count>0) { var source=Popups[0].Source; CloseMenus(ToolStripDropDownCloseReason.AppClicked); if(Hit(this,p)==source) return; } // a second click on its button only closes the menu
   if(PartAt(p)==9) { if(button==MouseButtons.Left) Send(0xA1,(IntPtr)9,IntPtr.Zero); return; }
   var hit=Hit(this,p); pressed=hit; if(button==MouseButtons.Left && hit!=this) hit.Focus(); if(!hit.IsDisposed) hit.Mouse(MouseKind.Down,At(hit,p,button,clicks,0));
  }
  internal void MouseReleased(Point p,MouseButtons button,int clicks) {
   var menu=MenuAt(p);
   if(pressedItem!=null || (menu!=null && pressed==null)) { var item=menu?.At(new Point(p.X-menu.Left,p.Y-menu.Top)); bool same=item==pressedItem; pressedItem=null; if(item!=null && same) menu.Press(item); return; }
   var target=pressed; pressed=null;
   if(target==null) { if(PartAt(p)==9) Send(0xA2,(IntPtr)9,IntPtr.Zero); return; }
   if(!target.IsDisposed && target.Enabled) target.Mouse(MouseKind.Up,At(target,p,button,clicks,0)); if(!IsDisposed) MouseMoved(p,MouseButtons.None);
  }
  internal void Wheeled(Point p,int delta) { HideTip(); if(Popups.Count>0 && MenuAt(p)==null) return; for(var c=Hit(this,p);c!=null;c=c.Parent) if(c.HasWheel) { c.Mouse(MouseKind.Wheel,At(c,p,MouseButtons.None,0,delta)); return; } }
  internal void CloseMenus(ToolStripDropDownCloseReason why) { foreach(var m in Enumerable.Reverse(Popups.ToArray())) m.Close(why); }
 }

 // The window itself. Its frame is drawn here, in the colors the form asks for, so it looks the same on every desktop.
 sealed class FormWindow : AC.Window {
// The picture is shown in bands, so a small animation sends only its own rows to the screen.
  sealed class Band : AC.Control { internal WriteableBitmap Bitmap; public override void Render(Avalonia.Media.DrawingContext context) { if(Bitmap!=null) context.DrawImage(Bitmap,new Rect(0,0,Bitmap.PixelSize.Width,Bitmap.PixelSize.Height),new Rect(Bounds.Size)); } }
  sealed class Picture : AC.Canvas {
   const int Rows=48; internal SKBitmap Whole; double scale; readonly List<Band> bands=new();
   internal bool Fit(int w,int h,double s) {
    if(Whole!=null && Whole.Width==w && Whole.Height==h && scale==s) return false; Drop(); scale=s; Whole=new SKBitmap(new SKImageInfo(w,h,SKColorType.Bgra8888,SKAlphaType.Premul));
    for(int y=0;y<h;y+=Rows) { int rows=Math.Min(Rows,h-y); var band=new Band { Bitmap=new WriteableBitmap(new PixelSize(w,rows),new Vector(96,96),Avalonia.Platform.PixelFormat.Bgra8888,Avalonia.Platform.AlphaFormat.Premul),Width=w/s,Height=rows/s,UseLayoutRounding=false }; SetTop(band,y/s); Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(band,BitmapInterpolationMode.None); Avalonia.Media.RenderOptions.SetEdgeMode(band,Avalonia.Media.EdgeMode.Aliased); bands.Add(band); Children.Add(band); }
    return true;
   }
   internal unsafe void Show(int top,int bottom) {
    for(int i=Math.Max(0,top/Rows);i<bands.Count && i*Rows<bottom;i++) { using(var fb=bands[i].Bitmap.Lock()) for(int y=0;y<fb.Size.Height;y++) Buffer.MemoryCopy((byte*)Whole.GetPixels()+(long)(i*Rows+y)*Whole.RowBytes,(byte*)fb.Address+(long)y*fb.RowBytes,fb.RowBytes,Whole.Width*4L); bands[i].InvalidateVisual(); }
   }
   internal void Drop() { Children.Clear(); foreach(var b in bands) b.Bitmap.Dispose(); bands.Clear(); Whole?.Dispose(); Whole=null; }
  }
  Form form; readonly Picture picture=new(); readonly AC.Canvas fields=new(); readonly AC.Panel root=new(); Rectangle dirty; bool queued,ours,fresh=true,allowClose,hotClose,downClose; DispatcherTimer settle; readonly Dictionary<TextBox,AC.TextBox> natives=new();
  protected override Type StyleKeyOverride=>typeof(AC.Window);
  internal FormWindow() {
   SystemDecorations=AC.SystemDecorations.None; TransparencyLevelHint=new[]{AC.WindowTransparencyLevel.Transparent}; Background=Avalonia.Media.Brushes.Transparent; TransparencyBackgroundFallback=Avalonia.Media.Brushes.Black; CanResize=true; Focusable=true;
   root.Children.Add(picture); root.Children.Add(fields); Content=root;
   AddHandler(KeyDownEvent,(_,e)=>Keyed(e,true),Avalonia.Interactivity.RoutingStrategies.Tunnel); AddHandler(KeyUpEvent,(_,e)=>Keyed(e,false),Avalonia.Interactivity.RoutingStrategies.Tunnel);
   Activated+=(_,_)=>form?.ActivatedByDesktop(true); Deactivated+=(_,_)=>form?.ActivatedByDesktop(false);
   PositionChanged+=(_,_)=>{ if(form==null || !IsVisible || WindowState!=AC.WindowState.Normal) return; ours=true; var p=Position; form.Location=new Point((int)Math.Round(p.X/Unit),(int)Math.Round(p.Y/Unit)+form.Caption); ours=false; };
   ScalingChanged+=(_,_)=>{ fresh=true; Dirty(form?.ClientRectangle ?? Rectangle.Empty); };
  }
  double Unit=>DesktopScaling>0?DesktopScaling:1;
  internal void Serve(Form next) { form=next; fresh=true; foreach(var n in natives.Values) fields.Children.Remove(n); natives.Clear(); Title=form.Text; ShowInTaskbar=form.ShowInTaskbar; Topmost=form.TopMost; if(form.Icon!=null) Icon=Application.WindowIcon(form.Icon,64); Decorate(); Limits(); Fade(form.Opacity); SizeFromForm();
   // The window stays maximized from page to page; the new page takes its size.
   if(WindowState==AC.WindowState.Maximized && ClientSize.Width>0) { ours=true; form.Size=new Size((int)Math.Round(ClientSize.Width),Math.Max(0,(int)Math.Round(ClientSize.Height)-form.Caption)); ours=false; }
   Dirty(form.ClientRectangle); form.Focusing(form.Focus0); }
  internal void Decorate() { if(form==null) return; CanResize=form.Resizable; CanMinimize=form.MinimizeBox; CanMaximize=form.MaximizeBox && form.Resizable; fresh=true; Redraw(); }
  internal void Limits() { if(form==null) return; var m=form.Floor; MinWidth=m.Width; MinHeight=m.Height+form.Caption; }
  internal void Fade(double value) { root.Opacity=value; }
  internal void SizeFromForm() { if(ours || form==null || WindowState==AC.WindowState.Maximized) return; ours=true; Width=form.Width; Height=form.Height+form.Caption; ours=false; fresh=true; Dirty(form.ClientRectangle); }
  internal void PlaceFromForm() { if(ours || form==null || !IsVisible) return; Position=Spot; }
  PixelPoint Spot=>new((int)Math.Round(form.Left*Unit),(int)Math.Round((form.Top-form.Caption)*Unit));
  internal void Apply(FormWindowState s)=>WindowState=s==FormWindowState.Maximized?AC.WindowState.Maximized:s==FormWindowState.Minimized?AC.WindowState.Minimized:AC.WindowState.Normal;
  internal void Appear(FormWindow owner,bool modal,bool quiet) {
   ShowActivated=!quiet; bool again=placed;
   if(form.StartPosition==FormStartPosition.CenterParent && owner!=null && !again) WindowStartupLocation=AC.WindowStartupLocation.CenterOwner;
   else if(form.StartPosition==FormStartPosition.Manual || again) { WindowStartupLocation=AC.WindowStartupLocation.Manual; Position=Spot; }
   else WindowStartupLocation=AC.WindowStartupLocation.CenterScreen;
   Paint(); placed=true; appeared=Environment.TickCount64; Apply(form.WindowState);
   if(modal && owner!=null && owner.IsVisible) _=ShowDialog(owner); else if(owner!=null && owner.IsVisible) Show(owner); else Show();
   form.Focusing(form.Focus0);
  }
  bool placed; long appeared;
  internal void Front() { if(!IsVisible) return; if(WindowState==AC.WindowState.Minimized) WindowState=AC.WindowState.Normal; Activate(); }
  internal void End() { allowClose=true; form=null; Close(); }
  protected override void OnClosing(AC.WindowClosingEventArgs e) { base.OnClosing(e); if(allowClose || form==null) return; e.Cancel=true; var f=form; Dispatcher.UIThread.Post(()=>f.Shut(e.CloseReason==AC.WindowCloseReason.OSShutdown?CloseReason.WindowsShutDown:CloseReason.UserClosing)); }
  protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
   base.OnPropertyChanged(change); if(form==null) return;
   if(change.Property==WindowStateProperty) { if(WindowState==AC.WindowState.Minimized && Environment.TickCount64-appeared<2000) return; /* a locked screen hides a window that has just opened */ form.StateFromDesktop(WindowState==AC.WindowState.Minimized?FormWindowState.Minimized:WindowState==AC.WindowState.Normal?FormWindowState.Normal:FormWindowState.Maximized); }
   else if(change.Property==ClientSizeProperty && !ours && IsVisible) {
    var next=new Size((int)Math.Round(ClientSize.Width),Math.Max(0,(int)Math.Round(ClientSize.Height)-form.Caption)); if(next==form.Size || next.Width<=0) return;
    if(settle==null) { settle=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(180) }; settle.Tick+=(_,_)=>{ settle.Stop(); sizing=false; form?.ResizedByDesktop(false); }; }
    if(!sizing) { sizing=true; form.ResizedByDesktop(true); } settle.Stop(); settle.Start();
    ours=true; form.Size=next; ours=false; fresh=true; Dirty(form.ClientRectangle);
   }
  }
  bool sizing;

  // ---- painting: only what changed, once per frame ----
  internal void Dirty(Rectangle r) { dirty=dirty.IsEmpty?r:Rectangle.Union(dirty,r); Queue(); }
  internal void Redraw() { fresh=true; Queue(); }
  internal void Queue() { if(queued || form==null) return; queued=true; Dispatcher.UIThread.Post(()=>{ queued=false; Paint(); },DispatcherPriority.Render); }
  bool Rounded=>form.WindowState!=FormWindowState.Maximized;
  internal static bool Painting; void Paint() { Painting=true; try { PaintNow(); } finally { Painting=false; } }
  void PaintNow() {
   if(form==null || form.IsDisposed || (dirty.IsEmpty && !fresh)) return; double scale=RenderScaling>0?RenderScaling:1; int w=(int)Math.Ceiling(form.Width*scale), h=(int)Math.Ceiling((form.Height+form.Caption)*scale); if(w<1 || h<1) return;
   if(picture.Fit(w,h,scale)) fresh=true;
   var area=fresh?form.ClientRectangle:Rectangle.Intersect(dirty,form.ClientRectangle); bool all=fresh; dirty=Rectangle.Empty; fresh=false; SyncFields(); if(area.IsEmpty) return;
   using(var canvas=new SKCanvas(picture.Whole)) {
    canvas.Scale((float)scale); int top=form.Caption; var whole=new SKRect(0,0,form.Width,form.Height+top);
    if(!all) canvas.ClipRect(new SKRect(area.Left-1,area.Top+top-1,area.Right+1,area.Bottom+top+1)); canvas.Clear(SKColors.Transparent);
    canvas.Save(); if(Rounded) { using var corner=new SKPath(); corner.AddRoundRect(whole,9,9); canvas.ClipPath(corner,SKClipOperation.Intersect,true); }
    if(top>0 && (all || area.Top<=1)) PaintCaption(canvas);
    canvas.Save(); canvas.Translate(0,top); canvas.ClipRect(new SKRect(0,0,form.Width,form.Height)); form.PaintAll(canvas,all?area:Rectangle.Inflate(area,1,1)); canvas.Restore(); canvas.Restore();
    if(Rounded) using(var line=new SKPaint { IsAntialias=true,Style=SKPaintStyle.Stroke,StrokeWidth=1,Color=form.BackColor.GetBrightness()<0.5f?new SKColor(255,255,255,38):new SKColor(0,0,0,46) }) canvas.DrawRoundRect(new SKRect(.5f,.5f,whole.Right-.5f,whole.Bottom-.5f),8.5f,8.5f,line);
    canvas.Flush();
   }
   picture.Show(all?0:(int)Math.Floor((area.Top+form.Caption-2)*scale),all?h:(int)Math.Ceiling((area.Bottom+form.Caption+2)*scale));
  }
  SKRect CloseBox=>new(form.Width-46,0,form.Width,Form.CaptionHeight);
  void PaintCaption(SKCanvas canvas) {
   Color back=form.CaptionBack.IsEmpty?form.BackColor:form.CaptionBack, ink=form.CaptionInk.IsEmpty?form.ForeColor:form.CaptionInk; bool active=IsActive;
   using var g=new Graphics(canvas); using(var brush=new SolidBrush(back)) g.FillRectangle(brush,new Rectangle(0,0,form.Width,Form.CaptionHeight));
   g.InterpolationMode=Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; int x=12; if(form.ShowIcon && form.Icon!=null) { g.DrawImage(GoodbyeTray.Program.Logo(16),10,8,16,16); x=32; }
   TextRenderer.DrawText(g,form.Text,GoodbyeTray.Fonts.Get("Segoe UI",9f),new Rectangle(x,0,Math.Max(1,form.Width-x-54),Form.CaptionHeight),active?ink:GoodbyeTray.Motion.Mix(back,ink,.55f),TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
   if(!form.ControlBox) return; var box=CloseBox; if(hotClose) using(var red=new SolidBrush(downClose?Color.FromArgb(148,20,18):Color.FromArgb(196,43,28))) g.FillRectangle(red,new Rectangle((int)box.Left,0,46,Form.CaptionHeight));
   g.SmoothingMode=Drawing.Drawing2D.SmoothingMode.AntiAlias; using var pen=new Pen(hotClose?Color.White:ink,1); float cx=box.MidX, cy=box.MidY; g.DrawLine(pen,cx-5,cy-5,cx+5,cy+5); g.DrawLine(pen,cx+5,cy-5,cx-5,cy+5);
  }

  // ---- text boxes ----
  static void Collect(Control c,List<TextBox> list) { foreach(var child in c.Controls.Items) { if(!child.OwnVisible) continue; if(child is TextBox t) list.Add(t); else Collect(child,list); } }
  void SyncFields() {
   var list=new List<TextBox>(); Collect(form,list);
   foreach(var gone in natives.Keys.Where(t=>!list.Contains(t)).ToList()) { fields.Children.Remove(natives[gone]); natives.Remove(gone); gone.Native=null; }
   foreach(var t in list) {
    if(!natives.TryGetValue(t,out var n)) {
     n=new AC.TextBox { BorderThickness=new Thickness(0),Padding=new Thickness(0),MinHeight=0,MinWidth=0,AcceptsReturn=t.Multiline,IsReadOnly=t.ReadOnly,TextWrapping=t.Multiline && t.WordWrap?Avalonia.Media.TextWrapping.Wrap:Avalonia.Media.TextWrapping.NoWrap,Text=t.Text,Watermark=t.Cue,MaxLength=t.MaxLength,VerticalContentAlignment=t.Multiline?Avalonia.Layout.VerticalAlignment.Top:Avalonia.Layout.VerticalAlignment.Center };
     if(t.Multiline) { AC.ScrollViewer.SetVerticalScrollBarVisibility(n,t.ScrollBars is ScrollBars.Vertical or ScrollBars.Both?AC.Primitives.ScrollBarVisibility.Auto:AC.Primitives.ScrollBarVisibility.Hidden); AC.ScrollViewer.SetHorizontalScrollBarVisibility(n,t.ScrollBars is ScrollBars.Horizontal or ScrollBars.Both?AC.Primitives.ScrollBarVisibility.Auto:AC.Primitives.ScrollBarVisibility.Disabled); }
     var field=t; var native=n; n.TextChanged+=(_,_)=>{ if(field.Native==native && field.Text!=(native.Text ?? "")) field.Text=native.Text; }; n.GotFocus+=(_,_)=>{ if(form!=null && form.Focus0!=field) form.Focusing(field); };
     natives[t]=n; t.Native=n; fields.Children.Add(n); if(form.Focus0==t) Dispatcher.UIThread.Post(()=>native.Focus());
    }
    var at=t.InRoot(Point.Empty); AC.Canvas.SetLeft(n,at.X); AC.Canvas.SetTop(n,at.Y+form.Caption); n.Width=t.Width; n.Height=t.Height; n.IsEnabled=t.Enabled; n.Watermark=t.Cue; n.IsReadOnly=t.ReadOnly;
    var font=t.Font; n.FontFamily=new Avalonia.Media.FontFamily(font.FontFamily.Face); n.FontSize=font.Em*font.FontFamily.Scale; n.FontWeight=(font.Style&System.Drawing.FontStyle.Bold)!=0?Avalonia.Media.FontWeight.Bold:Avalonia.Media.FontWeight.Normal;
    var ink=new Avalonia.Media.SolidColorBrush(Media(t.ForeColor)); n.Foreground=ink; n.CaretBrush=ink; n.Background=Avalonia.Media.Brushes.Transparent; n.SelectionBrush=new Avalonia.Media.SolidColorBrush(Media(GoodbyeTray.AppPalette.Accent)); n.SelectionForegroundBrush=new Avalonia.Media.SolidColorBrush(Media(GoodbyeTray.AppPalette.AccentInk));
   }
  }
  static Avalonia.Media.Color Media(Color c)=>Avalonia.Media.Color.FromArgb(c.A,c.R,c.G,c.B);
  internal void FocusNative(Control c) { if(c is TextBox t && t.Native!=null) { if(!t.Native.IsFocused) t.Native.Focus(); } else if(IsVisible) Focus(); }

  // ---- mouse ----
  static bool InField(Avalonia.Interactivity.RoutedEventArgs e)=>e.Source is Visual v && (v is AC.TextBox || v.FindAncestorOfType<AC.TextBox>()!=null);
  Point Client(PointerEventArgs e) { var p=e.GetPosition(this); return new Point((int)Math.Floor(p.X),(int)Math.Floor(p.Y)-form.Caption); }
  static MouseButtons Button(PointerUpdateKind k)=>k is PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.LeftButtonReleased?MouseButtons.Left:k is PointerUpdateKind.RightButtonPressed or PointerUpdateKind.RightButtonReleased?MouseButtons.Right:k is PointerUpdateKind.MiddleButtonPressed or PointerUpdateKind.MiddleButtonReleased?MouseButtons.Middle:MouseButtons.None;
  // The edge under the pointer, for a window that can be resized.
  AC.WindowEdge? EdgeAt(Point p) {
   if(!form.Resizable || form.WindowState==FormWindowState.Maximized) return null; const int e=5; int y=p.Y+form.Caption; bool l=p.X<e,r=p.X>=form.Width-e,t=y<e,b=y>=form.Height+form.Caption-e; bool nl=p.X<14,nr=p.X>=form.Width-14;
   if(t) return nl?AC.WindowEdge.NorthWest:nr?AC.WindowEdge.NorthEast:AC.WindowEdge.North; if(b) return nl?AC.WindowEdge.SouthWest:nr?AC.WindowEdge.SouthEast:AC.WindowEdge.South; return l?AC.WindowEdge.West:r?AC.WindowEdge.East:null;
  }
  Cursor shownCursor; AC.WindowEdge? edgeCursor;
  internal void PickCursor() { if(form==null || edgeCursor!=null) return; var want=form.CursorNow; if(want==shownCursor) return; shownCursor=want; Cursor=new Avalonia.Input.Cursor(Enum.Parse<StandardCursorType>(want.Kind)); }
  void EdgeCursor(AC.WindowEdge? edge) { if(edge==edgeCursor) return; edgeCursor=edge; shownCursor=null; if(edge==null) { PickCursor(); return; } Cursor=new Avalonia.Input.Cursor(edge switch { AC.WindowEdge.North=>StandardCursorType.TopSide,AC.WindowEdge.South=>StandardCursorType.BottomSide,AC.WindowEdge.West=>StandardCursorType.LeftSide,AC.WindowEdge.East=>StandardCursorType.RightSide,AC.WindowEdge.NorthWest=>StandardCursorType.TopLeftCorner,AC.WindowEdge.NorthEast=>StandardCursorType.TopRightCorner,AC.WindowEdge.SouthWest=>StandardCursorType.BottomLeftCorner,_=>StandardCursorType.BottomRightCorner }); }
  void HotClose(bool hot,bool down) { if(hot==hotClose && down==downClose) return; hotClose=hot; downClose=down; Redraw(); }
  protected override void OnPointerMoved(PointerEventArgs e) {
   base.OnPointerMoved(e); if(form==null) return; var p=Client(e); var now=e.GetCurrentPoint(this).Properties; bool held=now.IsLeftButtonPressed || now.IsRightButtonPressed;
   if(!held) EdgeCursor(EdgeAt(p)); if(InField(e)) { form.MouseLeft(); return; }
   if(p.Y<0 && !held) { form.MouseLeft(); HotClose(form.ControlBox && CloseBox.Contains(p.X,p.Y+form.Caption),false); return; } if(!downClose) HotClose(false,false);
   form.MouseMoved(p,now.IsLeftButtonPressed?MouseButtons.Left:now.IsRightButtonPressed?MouseButtons.Right:MouseButtons.None);
  }
  protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); if(form==null) return; HotClose(false,false); form.MouseLeft(); }
  protected override void OnPointerPressed(PointerPressedEventArgs e) {
   base.OnPointerPressed(e); if(form==null || InField(e)) return; var p=Client(e); var button=Button(e.GetCurrentPoint(this).Properties.PointerUpdateKind);
   if(button==MouseButtons.Left) {
    var edge=EdgeAt(p); if(edge!=null) { BeginResizeDrag(edge.Value,e); return; }
    if(p.Y<0) { if(form.ControlBox && CloseBox.Contains(p.X,p.Y+form.Caption)) { HotClose(true,true); return; } if(e.ClickCount==2 && form.MaximizeBox && form.Resizable) form.WindowState=form.WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized; else BeginMoveDrag(e); return; }
    if(form.PartAt(p)==2) { if(e.ClickCount==2) form.WindowState=form.WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized; else BeginMoveDrag(e); return; }
   }
   form.MousePressed(p,button,e.ClickCount);
  }
  protected override void OnPointerReleased(PointerReleasedEventArgs e) {
   base.OnPointerReleased(e); if(form==null || InField(e)) return; var p=Client(e);
   if(downClose) { bool yes=CloseBox.Contains(p.X,p.Y+form.Caption); HotClose(false,false); if(yes) form.Close(); return; }
   form.MouseReleased(p,Button(e.GetCurrentPoint(this).Properties.PointerUpdateKind),1);
  }
  protected override void OnPointerWheelChanged(PointerWheelEventArgs e) { base.OnPointerWheelChanged(e); if(form==null || InField(e)) return; form.Wheeled(Client(e),(int)Math.Round(e.Delta.Y*120)); }

  // ---- keys ----
  static Keys Code(Key key)=>key switch { Key.Back=>Keys.Back,Key.Tab=>Keys.Tab,Key.Enter=>Keys.Enter,Key.Escape=>Keys.Escape,Key.Space=>Keys.Space,Key.PageUp=>Keys.PageUp,Key.PageDown=>Keys.PageDown,Key.End=>Keys.End,Key.Home=>Keys.Home,Key.Left=>Keys.Left,Key.Up=>Keys.Up,Key.Right=>Keys.Right,Key.Down=>Keys.Down,Key.Delete=>Keys.Delete,Key.F4=>Keys.F4,>=Key.A and <=Key.Z=>Keys.A+(key-Key.A),>=Key.D0 and <=Key.D9=>(Keys)(48+(key-Key.D0)),_=>Keys.None };
  void Keyed(Avalonia.Input.KeyEventArgs e,bool down) {
   if(form==null) return; var code=Code(e.Key); if(code==Keys.None) return;
   var data=code|((e.KeyModifiers&KeyModifiers.Shift)!=0?Keys.Shift:0)|((e.KeyModifiers&KeyModifiers.Control)!=0?Keys.Control:0)|((e.KeyModifiers&KeyModifiers.Alt)!=0?Keys.Alt:0);
   // A text box keeps the keys it types and moves with; the form only sees those that mean something to a window.
   if(form.Focus0 is TextBox t && form.Popups.Count==0) { bool window=code is Keys.Escape or Keys.Tab || (code==Keys.Enter && !(t.Multiline && t.AcceptsReturn)); if(!window && (data&(Keys.Control|Keys.Alt))==0 && !(code is Keys.Up or Keys.Down && !t.Multiline)) return; }
   if(form.KeyPressed(data,down)) e.Handled=true;
  }
 }

 public class ApplicationContext { Form main; public ApplicationContext() { } public ApplicationContext(Form main) { MainForm=main; } public Form MainForm { get=>main; set { if(main!=null) main.FormClosed-=Gone; main=value; if(main!=null) main.FormClosed+=Gone; } } void Gone(object sender,FormClosedEventArgs e) { if(sender==main) ExitThread(); } public void ExitThread()=>Application.Stop(); }
 public static class Application {
  sealed class App : Avalonia.Application { public override void Initialize() { Styles.Add(new Avalonia.Themes.Simple.SimpleTheme()); Name="GoodbyeDPI"; } }
  // Pictures only (previews): no display is needed and no window opens.
  internal static bool Headless; static bool ready; static Threading.CancellationTokenSource stop=new();
  public static string ExecutablePath=>Environment.ProcessPath; public static string StartupPath=>AppContext.BaseDirectory;
  public static void EnableVisualStyles() { } public static void SetCompatibleTextRenderingDefault(bool value) { }
  internal static void Begin() {
   if(ready) return; ready=true;
   if(!Headless) AppBuilder.Configure<App>().UsePlatformDetect().With(new X11PlatformOptions { WmClass="goodbyedpi-tray" }).SetupWithoutStarting();
   AvaloniaSynchronizationContext.InstallIfNeeded();
  }
  public static void Run(ApplicationContext context) { Begin(); if(context.MainForm!=null) context.MainForm.Visible=true; Dispatcher.UIThread.MainLoop(stop.Token); }
  public static void Run(Form form)=>Run(new ApplicationContext(form));
  internal static void Stop()=>Dispatcher.UIThread.Post(()=>stop.Cancel()); public static void Exit()=>Stop(); public static void ExitThread()=>Stop();
  public static void DoEvents()=>Dispatcher.UIThread.RunJobs();
  internal static AC.WindowIcon WindowIcon(Icon icon,int size)=>new(new MemoryStream(icon.Png(size)));
  internal static bool DesktopIsDark { get { var settings=Avalonia.Application.Current?.PlatformSettings; return settings!=null && settings.GetColorValues().ThemeVariant==Avalonia.Platform.PlatformThemeVariant.Dark; } }
 }
 public sealed class Screen {
  public Rectangle Bounds { get; private init; } public Rectangle WorkingArea { get; private init; } public bool Primary { get; private init; }
  static Screen[] all; static AC.Window probe;
  public static Screen[] AllScreens { get {
   if(all!=null) return all; var plain=new[]{new Screen { Bounds=new Rectangle(0,0,1920,1080),WorkingArea=new Rectangle(0,0,1920,1040),Primary=true }}; if(Application.Headless) return all=plain;
   Application.Begin(); probe??=new AC.Window(); var found=probe.Screens.All.Select(s=>new Screen { Bounds=Rect(s.Bounds,s.Scaling),WorkingArea=Rect(s.WorkingArea,s.Scaling),Primary=s.IsPrimary }).ToArray(); probe.Screens.Changed+=(_,_)=>all=null; return all=found.Length>0?found:plain;
  } }
  static Rectangle Rect(PixelRect r,double s)=>new((int)(r.X/s),(int)(r.Y/s),(int)(r.Width/s),(int)(r.Height/s));
  public static Screen PrimaryScreen=>AllScreens.FirstOrDefault(s=>s.Primary) ?? AllScreens[0];
  public static Screen FromRectangle(Rectangle r)=>AllScreens.FirstOrDefault(s=>s.Bounds.IntersectsWith(r)) ?? PrimaryScreen; public static Screen FromControl(Control c)=>FromRectangle(c.RectangleToScreen(c.ClientRectangle)); public static Screen FromPoint(Point p)=>FromRectangle(new Rectangle(p,new Size(1,1))); public static Screen FromHandle(IntPtr h)=>PrimaryScreen;
 }
 public static class Clipboard {
  public static void SetText(string text) { var any=AC.TopLevel.GetTopLevel(Form.Open.Select(f=>FormWindowOf(f)).FirstOrDefault(w=>w!=null)); if(any?.Clipboard==null) throw new InvalidOperationException("clipboard"); _=any.Clipboard.SetTextAsync(text); }
  static AC.Window FormWindowOf(Form f)=>f.Frame0;
 }
 public sealed class NotifyIcon : Component {
  AC.TrayIcon icon; bool visible; string text=""; Icon picture; ContextMenuStrip menu; AC.NativeMenu native;
  public Icon Icon { get=>picture; set { picture=value; Sync(); } } public string Text { get=>text; set { text=value; Sync(); } } public bool Visible { get=>visible; set { visible=value; Sync(); } }
  public ContextMenuStrip ContextMenuStrip { get=>menu; set { menu=value; if(value!=null) value.Edited+=Rebuild; Sync(); } }
  public event MouseEventHandler MouseClick; public event EventHandler BalloonTipClicked,DoubleClick;
  public void ShowBalloonTip(int wait,string title,string body,ToolTipIcon kind)=>GoodbyeTray.Toast.Show(title,body,null,()=>BalloonTipClicked?.Invoke(this,EventArgs.Empty));
  void Sync() {
   if(Application.Headless) return; if(icon==null) { if(!visible || picture==null) return; icon=new AC.TrayIcon(); icon.Clicked+=(_,_)=>MouseClick?.Invoke(this,new MouseEventArgs(MouseButtons.Left,1,0,0,0)); native=new AC.NativeMenu(); native.Opening+=(_,_)=>menu?.AskOpening(); native.NeedsUpdate+=(_,_)=>menu?.AskOpening(); Fill(); icon.Menu=native; }
   icon.Icon=Application.WindowIcon(picture,64); icon.ToolTipText=text; icon.IsVisible=visible;
  }
  bool queued; void Rebuild() { if(native==null || queued) return; queued=true; Dispatcher.UIThread.Post(()=>{ queued=false; if(native!=null) Fill(); }); }
  string last; static string Print(ToolStripItemCollection items)=>String.Join("\n",items.Items.Select(i=>i.GetType().Name+i.Text+i.Enabled+i.Available+(i is ToolStripMenuItem m && m.HasDropDownItems?Print(m.DropDownItems):"")));
  void Fill() { if(menu==null) return; string now=Print(menu.Items); if(now==last) return; last=now; native.Items.Clear(); Fill(native,menu.Items); }
  static void Fill(AC.NativeMenu to,ToolStripItemCollection items) {
   foreach(ToolStripItem i in items) { if(!i.Available) continue; if(i is ToolStripSeparator) { to.Items.Add(new AC.NativeMenuItemSeparator()); continue; } var item=new AC.NativeMenuItem(i.Text) { IsEnabled=i.Enabled }; if(i is ToolStripMenuItem m && m.HasDropDownItems) { item.Menu=new AC.NativeMenu(); Fill(item.Menu,m.DropDownItems); } else { var press=i; item.Click+=(_,_)=>press.PerformClick(); } to.Items.Add(item); }
  }
  protected override void Dispose(bool disposing) { if(icon!=null) { icon.IsVisible=false; icon.Dispose(); icon=null; native=null; } base.Dispose(disposing); }
 }
}
