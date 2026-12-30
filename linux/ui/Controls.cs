// The part of Windows Forms the app's windows use: controls without windows of their own, laid out by the same rules and
// painted into one picture per form. Window.cs puts that picture on the screen. Copyright 2026 Furkan (trfurkan), Apache License 2.0.
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using SkiaSharp;

namespace System.Windows.Forms {
 public enum DockStyle { None,Top,Bottom,Left,Right,Fill }
 [Flags] public enum AnchorStyles { None=0,Top=1,Bottom=2,Left=4,Right=8 }
 public enum SizeType { AutoSize,Absolute,Percent }
 public enum FlowDirection { LeftToRight,TopDown,RightToLeft,BottomUp }
 public enum DialogResult { None,OK,Cancel,Abort,Retry,Ignore,Yes,No }
 public enum MessageBoxButtons { OK,OKCancel,AbortRetryIgnore,YesNoCancel,YesNo,RetryCancel }
 public enum MessageBoxIcon { None=0,Error=16,Question=32,Warning=48,Information=64 }
 public enum MessageBoxDefaultButton { Button1=0,Button2=256,Button3=512 }
 public enum LinkBehavior { SystemDefault,AlwaysUnderline,HoverUnderline,NeverUnderline }
 public enum BorderStyle { None,FixedSingle,Fixed3D }
 public enum ScrollBars { None,Horizontal,Vertical,Both }
 public enum ProgressBarStyle { Blocks,Continuous,Marquee }
 public enum ToolTipIcon { None,Info,Warning,Error }
 [Flags] public enum MouseButtons { None=0,Left=0x100000,Right=0x200000,Middle=0x400000 }
 public enum AccessibleRole { Default=-1,None=0,PushButton,StaticText,Text,Grouping,List,ScrollBar,HelpBalloon }
 [Flags] public enum ControlStyles { UserPaint=2,ResizeRedraw=16,StandardClick=256,Selectable=512,SupportsTransparentBackColor=2048,AllPaintingInWmPaint=8192,OptimizedDoubleBuffer=131072 }
 [Flags] public enum Keys { None=0,Back=8,Tab=9,Enter=13,Escape=27,Space=32,PageUp=33,PageDown=34,End=35,Home=36,Left=37,Up=38,Right=39,Down=40,Delete=46,A=65,C=67,V=86,X=88,F4=115,KeyCode=0xFFFF,Shift=0x10000,Control=0x20000,Alt=0x40000,Modifiers=~0xFFFF }
 public delegate void MethodInvoker();
 public delegate void PaintEventHandler(object sender,PaintEventArgs e);
 public delegate void MouseEventHandler(object sender,MouseEventArgs e);
 public delegate void KeyEventHandler(object sender,KeyEventArgs e);
 public delegate void LayoutEventHandler(object sender,LayoutEventArgs e);
 public sealed class PaintEventArgs : EventArgs { public Graphics Graphics { get; } public Rectangle ClipRectangle { get; } public PaintEventArgs(Graphics g,Rectangle clip) { Graphics=g; ClipRectangle=clip; } }
 public sealed class MouseEventArgs : EventArgs { public MouseButtons Button { get; } public int Clicks { get; } public int X { get; } public int Y { get; } public int Delta { get; } public Point Location=>new(X,Y); public MouseEventArgs(MouseButtons button,int clicks,int x,int y,int delta) { Button=button; Clicks=clicks; X=x; Y=y; Delta=delta; } }
 public sealed class KeyEventArgs : EventArgs { public Keys KeyData { get; } public Keys KeyCode=>KeyData&Keys.KeyCode; public Keys Modifiers=>KeyData&Keys.Modifiers; public bool Control=>(KeyData&Keys.Control)!=0; public bool Shift=>(KeyData&Keys.Shift)!=0; public bool Alt=>(KeyData&Keys.Alt)!=0; public bool Handled { get; set; } public bool SuppressKeyPress { get; set; } public KeyEventArgs(Keys data) { KeyData=data; } }
 public sealed class LayoutEventArgs : EventArgs { }
 public interface IWin32Window { IntPtr Handle { get; } }
 public interface IButtonControl { DialogResult DialogResult { get; set; } void NotifyDefault(bool value); void PerformClick(); }
 public struct Message { public IntPtr HWnd,WParam,LParam,Result; public int Msg; }
 public class CreateParams { public int ExStyle { get; set; } public int Style { get; set; } public int ClassStyle { get; set; } }
 public readonly record struct Padding(int Left,int Top,int Right,int Bottom) {
  public Padding(int all) : this(all,all,all,all) { }
  public static readonly Padding Empty=new(0);
  public int Horizontal=>Left+Right; public int Vertical=>Top+Bottom;
 }
 public sealed class Cursor { internal readonly string Kind; internal Cursor(string kind) { Kind=kind; } }
 public static class Cursors { public static readonly Cursor Default=new("Arrow"),Hand=new("Hand"),IBeam=new("Ibeam"),Help=new("Help"); }

 public class ControlCollection : IEnumerable {
  internal readonly List<Control> Items=new(); protected readonly Control Owner;
  internal ControlCollection(Control owner) { Owner=owner; }
  public int Count=>Items.Count; public Control this[int i]=>Items[i]; public IEnumerator GetEnumerator()=>Items.ToArray().GetEnumerator();
  public void Add(Control control) { control.Parent?.Controls.Remove(control); Items.Add(control); control.Attach(Owner); }
  public void Remove(Control control) { if(Items.Remove(control)) { Owner.Invalidate(control.Bounds); control.Detach(); Owner.LayoutUp(); } }
  public bool Contains(Control control)=>Items.Contains(control);
  public void SetChildIndex(Control control,int index) { Items.Remove(control); Items.Insert(Math.Min(index,Items.Count),control); Owner.LayoutUp(); Owner.Invalidate(); }
 }

 public class Control : Component,IWin32Window {
  static int handles; static readonly Dictionary<IntPtr,WeakReference<Control>> byHandle=new();
  internal static Control FromHandle(IntPtr handle) { lock(byHandle) return byHandle.TryGetValue(handle,out var r) && r.TryGetTarget(out var c)?c:null; }
  public ControlCollection Controls { get; }
  public Control Parent { get; private set; }
  string text=""; Rectangle bounds; bool visible=true,enabled=true,autoSize; Font font; Color back,fore; Cursor cursor; DockStyle dock; AnchorStyles anchor=AnchorStyles.Top|AnchorStyles.Left; Padding margin=new(3),padding; Size minimum;
  ControlStyles styles=ControlStyles.StandardClick|ControlStyles.Selectable|ControlStyles.UserPaint;
  int suspended; bool layoutWanted,inLayout,inParentLayout; IntPtr handle; (int Left,int Top,int Right,int Bottom) edges; Region region;
  public Control() { Controls=MakeControls(); bounds=new Rectangle(Point.Empty,DefaultSize); Specified=bounds.Size; visible=!(this is Form) && !(this is ToolStripDropDown); }
  protected virtual ControlCollection MakeControls()=>new(this);
  protected virtual Size DefaultSize=>Size.Empty;
  public object Tag { get; set; } public string Name { get; set; } public bool TabStop { get; set; }=true; public int TabIndex { get; set; }=-1;
  public string AccessibleName { get; set; } public string AccessibleDescription { get; set; } public AccessibleRole AccessibleRole { get; set; }
  public bool IsDisposed { get; private set; } public bool Disposing { get; private set; }
  public int DeviceDpi=>96; // the window scales the whole picture, so sizes stay as written
  protected bool DoubleBuffered { get; set; } protected bool ResizeRedraw { get; set; }
  protected void SetStyle(ControlStyles style,bool on) { styles=on?styles|style:styles&~style; }
  protected void UpdateStyles() { }
  internal bool Has(ControlStyles style)=>(styles&style)==style;

  // ---- place and size ----
  public Rectangle Bounds { get=>bounds; set=>SetBounds(value.X,value.Y,value.Width,value.Height); }
  public Point Location { get=>bounds.Location; set=>SetBounds(value.X,value.Y,bounds.Width,bounds.Height); }
  public Size Size { get=>bounds.Size; set=>SetBounds(bounds.X,bounds.Y,value.Width,value.Height); }
  public int Width { get=>bounds.Width; set=>SetBounds(bounds.X,bounds.Y,value,bounds.Height); }
  public int Height { get=>bounds.Height; set=>SetBounds(bounds.X,bounds.Y,bounds.Width,value); }
  public int Left { get=>bounds.Left; set=>SetBounds(value,bounds.Y,bounds.Width,bounds.Height); }
  public int Top { get=>bounds.Top; set=>SetBounds(bounds.X,value,bounds.Width,bounds.Height); }
  public int Right=>bounds.Right; public int Bottom=>bounds.Bottom;
  public Size ClientSize { get=>bounds.Size; set=>Size=value; }
  public Rectangle ClientRectangle=>new(Point.Empty,ClientSize);
  public Size MinimumSize { get=>minimum; set { minimum=value; SetBounds(bounds.X,bounds.Y,bounds.Width,bounds.Height); LimitsChanged(); } }
  internal virtual void LimitsChanged() { } internal virtual Size Floor=>minimum;
  // Whether the wheel does something here; otherwise it goes to the parent.
  internal bool HasWheel=>MouseWheel!=null || GetType().GetMethod("OnMouseWheel",Reflection.BindingFlags.Instance|Reflection.BindingFlags.NonPublic)?.DeclaringType!=typeof(Control);
  internal Size Specified; // the size the code asked for, which docking does not change
  public Size PreferredSize=>GetPreferredSize(Size.Empty);
  public void SetBounds(int x,int y,int width,int height) {
   var least=Floor; width=Math.Max(Math.Max(0,width),least.Width); height=Math.Max(Math.Max(0,height),least.Height);
   var next=new Rectangle(x,y,width,height);
   if(!inParentLayout) { if(next.Width!=bounds.Width || dock==DockStyle.None) Specified.Width=width; if(next.Height!=bounds.Height || dock==DockStyle.None) Specified.Height=height; }
   if(next==bounds) return;
   var old=bounds; Parent?.Invalidate(old); bounds=next; Parent?.Invalidate(next);
   if(!inParentLayout) RememberEdges();
   if(old.Location!=next.Location) OnMove(EventArgs.Empty);
   if(old.Size!=next.Size) OnSizeChanged(EventArgs.Empty);
   if(!inParentLayout && Parent!=null && !(this is ToolStripDropDown)) Parent.LayoutUp();
  }
  internal void Place(Rectangle r) { bool was=inParentLayout; inParentLayout=true; try { SetBounds(r.X,r.Y,r.Width,r.Height); } finally { inParentLayout=was; } }
  void RememberEdges() { if(Parent==null) return; var area=Parent.ClientSize; edges=(bounds.Left,bounds.Top,area.Width-bounds.Right,area.Height-bounds.Bottom); }
  public Padding Margin { get=>margin; set { if(margin==value) return; margin=value; Parent?.LayoutUp(); } }
  public Padding Padding { get=>padding; set { if(padding==value) return; padding=value; LayoutUp(); Invalidate(); } }
  public DockStyle Dock { get=>dock; set { if(dock==value) return; dock=value; Parent?.LayoutUp(); } }
  public AnchorStyles Anchor { get=>anchor; set { anchor=value; dock=DockStyle.None; RememberEdges(); Parent?.LayoutUp(); } }
  public virtual bool AutoSize { get=>autoSize; set { if(autoSize==value) return; autoSize=value; LayoutUp(); } }
  public virtual Size GetPreferredSize(Size proposed)=>Specified.IsEmpty?bounds.Size:Specified;
  internal Size Wanted(Size room) { var s=AutoSize?GetPreferredSize(room):Specified; return new Size(Math.Max(s.Width,minimum.Width),Math.Max(s.Height,minimum.Height)); }
  public void SuspendLayout() { suspended++; }
  public void ResumeLayout() { ResumeLayout(true); }
  public void ResumeLayout(bool perform) { if(suspended>0) suspended--; if(suspended==0 && layoutWanted && perform) LayoutUp(); }
  public void PerformLayout() {
   if(IsDisposed || Disposing) return; if(suspended>0 || inLayout) { layoutWanted=true; return; }
   for(int pass=0;pass<3;pass++) { layoutWanted=false; inLayout=true; try { OnLayout(new LayoutEventArgs()); } finally { inLayout=false; } if(!layoutWanted) break; }
  }
  // Something inside changed: every parent that sizes itself by its content is laid out again, from the outside in.
  internal void LayoutUp() {
   var chain=new List<Control> { this }; for(var c=this;c.Parent!=null && !c.inParentLayout && !c.Parent.inLayout && (c.AutoSize || c.Parent is TableLayoutPanel || c.Parent is FlowLayoutPanel);c=c.Parent) chain.Add(c.Parent);
   for(int i=chain.Count-1;i>=0;i--) chain[i].PerformLayout();
  }
  protected virtual void OnLayout(LayoutEventArgs e) { Layout?.Invoke(this,e); ArrangeChildren(); }
  internal virtual void ArrangeChildren() {
   var room=new Rectangle(padding.Left,padding.Top,ClientSize.Width-padding.Horizontal,ClientSize.Height-padding.Vertical);
   for(int i=Controls.Count-1;i>=0;i--) {
    if(i>=Controls.Count) continue; var c=Controls[i]; if(!c.visible) continue;
    if(c.dock==DockStyle.None) { Anchored(c); continue; }
    var want=c.Wanted(room.Size); int w=Math.Max(0,room.Width), h=Math.Max(0,room.Height);
    switch(c.dock) {
     case DockStyle.Top: c.Place(new Rectangle(room.X,room.Y,w,want.Height)); room.Y+=c.Height; room.Height-=c.Height; break;
     case DockStyle.Bottom: c.Place(new Rectangle(room.X,room.Bottom-want.Height,w,want.Height)); room.Height-=c.Height; break;
     case DockStyle.Left: c.Place(new Rectangle(room.X,room.Y,want.Width,h)); room.X+=c.Width; room.Width-=c.Width; break;
     case DockStyle.Right: c.Place(new Rectangle(room.Right-want.Width,room.Y,want.Width,h)); room.Width-=c.Width; break;
     default: c.Place(new Rectangle(room.X,room.Y,w,h)); break;
    }
   }
  }
  void Anchored(Control c) {
   var size=c.AutoSize?c.Wanted(ClientSize):c.bounds.Size; var r=new Rectangle(c.bounds.Location,size); var area=ClientSize; var a=c.anchor;
   if((a&AnchorStyles.Right)!=0) { if((a&AnchorStyles.Left)!=0) r.Width=Math.Max(0,area.Width-c.edges.Right-r.X); else r.X=area.Width-c.edges.Right-r.Width; }
   if((a&AnchorStyles.Bottom)!=0) { if((a&AnchorStyles.Top)!=0) r.Height=Math.Max(0,area.Height-c.edges.Bottom-r.Y); else r.Y=area.Height-c.edges.Bottom-r.Height; }
   c.Place(r);
  }
  public void Scale(SizeF factor) { } // only for screens the app scales itself; here the window does

  // ---- tree ----
  internal void Attach(Control parent) {
   Parent=parent; RememberEdges();
   if(parent.IsHandleCreated) CreateAll();
   if(font==null) FontUp(); if(back.IsEmpty) OnBackColorChanged(EventArgs.Empty);
   if(visible && parent.Visible) ShownUp();
   parent.LayoutUp(); parent.Invalidate(bounds);
  }
  internal void Detach() { bool was=Visible; if(ContainsFocus) Root()?.Focusing(null); Parent=null; if(was && visible) ShownUp(); }
  void FontUp() { OnFontChanged(EventArgs.Empty); foreach(Control c in Controls) if(c.font==null) c.FontUp(); }
  void ShownUp() { OnVisibleChanged(EventArgs.Empty); foreach(Control c in Controls) if(c.visible) c.ShownUp(); }
  public Form FindForm() { for(var c=this;c!=null;c=c.Parent) if(c is Form f) return f; return null; }
  // The form that has the window (a form inside another one has none). A menu belongs to the form it is open over.
  internal Form Root() { var c=this; while(c.Parent!=null) c=c.Parent; return c is ToolStripDropDown menu?menu.Host:c as Form; }
  public bool IsHandleCreated=>handle!=IntPtr.Zero;
  public IntPtr Handle { get { if(handle==IntPtr.Zero && !IsDisposed) CreateAll(); return handle; } }
  protected internal virtual void CreateHandle() { if(!IsHandleCreated) CreateAll(); }
  internal void CreateAll() {
   if(!IsHandleCreated) { handle=(IntPtr)Threading.Interlocked.Increment(ref handles); lock(byHandle) byHandle[handle]=new WeakReference<Control>(this); OnHandleCreated(EventArgs.Empty); }
   foreach(Control c in Controls) c.CreateAll();
  }
  protected virtual CreateParams CreateParams=>new();
  protected virtual void WndProc(ref Message m) { if(m.Msg==0x84) m.Result=(IntPtr)1; }
  internal IntPtr Send(int msg,IntPtr w,IntPtr l) { var m=new Message { HWnd=handle,Msg=msg,WParam=w,LParam=l }; WndProc(ref m); return m.Result; }
  protected override void Dispose(bool disposing) {
   if(disposing && !IsDisposed) {
    Disposing=true; if(IsHandleCreated) { OnHandleDestroyed(EventArgs.Empty); lock(byHandle) byHandle.Remove(handle); }
    foreach(Control c in Controls) c.Dispose();
    Parent?.Controls.Remove(this); handle=IntPtr.Zero; Disposing=false; IsDisposed=true; ToolTip.Forget(this);
   }
   base.Dispose(disposing);
  }

  // ---- look ----
  public virtual string Text { get=>text; set { value??=""; if(text==value) return; text=value; OnTextChanged(EventArgs.Empty); Invalidate(); if(AutoSize) LayoutUp(); } }
  static readonly Font standard=new("Segoe UI",9);
  public virtual Font Font { get=>font ?? Parent?.Font ?? standard; set { if(font==value) return; font=value; FontUp(); Invalidate(); LayoutUp(); } }
  public virtual Color BackColor { get=>!back.IsEmpty?back:Parent?.BackColor ?? SystemColors.Control; set { if(back==value) return; back=value; BackUp(); Invalidate(); } }
  void BackUp() { OnBackColorChanged(EventArgs.Empty); foreach(Control c in Controls) if(c.back.IsEmpty) c.BackUp(); }
  public virtual Color ForeColor { get=>!fore.IsEmpty?fore:Parent?.ForeColor ?? SystemColors.ControlText; set { if(fore==value) return; fore=value; Invalidate(); } }
  public Cursor Cursor { get=>cursor ?? Parent?.Cursor ?? Cursors.Default; set { if(cursor==value) return; cursor=value; Root()?.CursorChanged(); } }
  public Region Region { get=>region; set { region=value; if(!FormWindow.Painting) Invalidate(); } }
  public bool Visible { get=>visible && (Parent==null || Parent.Visible); set { if(visible!=value) SetVisible(value); } }
  internal virtual void SetVisible(bool on) {
   if(!on && ContainsFocus) Root()?.Focusing(null);
   visible=on; Parent?.Invalidate(bounds);
   if(Parent==null || Parent.Visible) ShownUp();
   Parent?.LayoutUp(); if(on) { PerformLayout(); Invalidate(); }
  }
  internal bool OwnVisible=>visible;
  public void Show()=>Visible=true; public void Hide()=>Visible=false;
  public bool Enabled { get=>enabled && (Parent==null || Parent.Enabled); set { if(enabled==value) return; bool was=Enabled; enabled=value; if(was!=Enabled) EnabledUp(); } }
  void EnabledUp() { OnEnabledChanged(EventArgs.Empty); Invalidate(); foreach(Control c in Controls) if(c.enabled) c.EnabledUp(); }
  public void Invalidate()=>Invalidate(ClientRectangle);
  public void Invalidate(bool children)=>Invalidate(ClientRectangle);
  public void Invalidate(Rectangle r) {
   if(r.IsEmpty) return;
   for(var c=this;c!=null;c=c.Parent) {
    if(!c.visible) return; r.Intersect(c.ClientRectangle); if(r.IsEmpty) return;
    if(c.Parent==null) { if(c is Form f) f.Dirty(r); else if(c is ToolStripDropDown d) d.Host?.Dirty(); return; }
    r.Offset(c.bounds.Location);
   }
  }
  public void Update()=>Root()?.PaintSoon();
  public void Refresh() { Invalidate(); Update(); }
  public Graphics CreateGraphics()=>Graphics.FromImage(new Bitmap(1,1));
  public void DrawToBitmap(Bitmap bitmap,Rectangle target) { using var canvas=new SKCanvas(bitmap.Pixels); canvas.Translate(target.X,target.Y); PaintTree(canvas,ClientRectangle); }
  internal void PaintTree(SKCanvas canvas,Rectangle dirty) {
   using(var g=new Graphics(canvas)) OnPaintBackground(new PaintEventArgs(g,dirty));
   using(var g=new Graphics(canvas)) OnPaint(new PaintEventArgs(g,dirty));
   for(int i=Controls.Count-1;i>=0;i--) {
    var c=Controls[i]; if(!c.visible || !c.bounds.IntersectsWith(dirty)) continue;
    var part=Rectangle.Intersect(c.bounds,dirty); part.Offset(-c.bounds.X,-c.bounds.Y);
    int saved=canvas.Save(); canvas.Translate(c.bounds.X,c.bounds.Y); canvas.ClipRect(new SKRect(0,0,c.bounds.Width,c.bounds.Height)); if(c.region?.Path!=null) canvas.ClipPath(c.region.Path,SKClipOperation.Intersect,true);
    c.PaintTree(canvas,part); canvas.RestoreToCount(saved);
   }
  }

  // ---- points ----
  internal Point InRoot(Point p) { for(var c=this;c.Parent!=null;c=c.Parent) p.Offset(c.bounds.Location); return p; }
  public Point PointToScreen(Point p) { p=InRoot(p); var top=this; while(top.Parent!=null) top=top.Parent; if(top is ToolStripDropDown d) { p.Offset(d.Location); top=d.Host; } if(top!=null) p.Offset(top.Location); return p; }
  public Point PointToClient(Point p) { var zero=PointToScreen(Point.Empty); return new Point(p.X-zero.X,p.Y-zero.Y); }
  public Rectangle RectangleToScreen(Rectangle r)=>new(PointToScreen(r.Location),r.Size);
  public Rectangle RectangleToClient(Rectangle r)=>new(PointToClient(r.Location),r.Size);

  // ---- focus, mouse and keys ----
  public bool Focused=>Root()?.Focus0==this; public bool ContainsFocus { get { for(var c=Root()?.Focus0;c!=null;c=c.Parent) if(c==this) return true; return false; } }
  protected virtual bool ShowFocusCues=>Root()?.KeyboardUsed ?? false;
  public bool CanFocus=>Visible && Enabled && Has(ControlStyles.Selectable);
  public bool Focus() { if(!CanFocus) return false; Root()?.Focusing(this); return Focused; }
  public bool Capture { get=>Root()?.Captured==this; set { var root=Root(); if(root==null) return; if(value) root.Captured=this; else if(root.Captured==this) { root.Captured=null; OnMouseCaptureChanged(EventArgs.Empty); } } }
  internal void Got(bool on) { if(on) OnGotFocus(EventArgs.Empty); else OnLostFocus(EventArgs.Empty); for(var c=Parent;c!=null;c=c.Parent) { if(on) c.OnEnter(EventArgs.Empty); else c.OnLeave(EventArgs.Empty); } }
  internal enum MouseKind { Move,Down,Up,Enter,Leave,Wheel }
  internal void Mouse(MouseKind kind,MouseEventArgs e) {
   switch(kind) {
    case MouseKind.Move: OnMouseMove(e); break; case MouseKind.Down: OnMouseDown(e); break; case MouseKind.Enter: OnMouseEnter(EventArgs.Empty); break; case MouseKind.Leave: OnMouseLeave(EventArgs.Empty); break; case MouseKind.Wheel: OnMouseWheel(e); break;
    case MouseKind.Up: if(Has(ControlStyles.StandardClick) && ClientRectangle.Contains(e.Location)) { OnClick(e); if(!IsDisposed) OnMouseClick(e); } if(!IsDisposed) OnMouseUp(e); break;
   }
  }
  internal bool Key(Keys data,bool down) {
   if(!down) { var up=new KeyEventArgs(data); OnKeyUp(up); return up.Handled; }
   var m=new Message { HWnd=handle,Msg=0x100,WParam=(IntPtr)(int)(data&Keys.KeyCode) };
   if(ProcessCmdKey(ref m,data)) return true;
   if(!IsInputKey(data) && ProcessDialogKey(data)) return true;
   var e=new KeyEventArgs(data); OnKeyDown(e); return e.Handled;
  }
  protected virtual bool ProcessCmdKey(ref Message msg,Keys keyData)=>Parent!=null && Parent.ProcessCmdKey(ref msg,keyData);
  protected virtual bool ProcessDialogKey(Keys keyData)=>Parent!=null && Parent.ProcessDialogKey(keyData);
  protected virtual bool IsInputKey(Keys keyData)=>false;
  protected virtual void OnClick(EventArgs e)=>Click?.Invoke(this,e);
  protected virtual void OnMouseClick(MouseEventArgs e)=>MouseClick?.Invoke(this,e);
  protected virtual void OnMouseMove(MouseEventArgs e)=>MouseMove?.Invoke(this,e);
  protected virtual void OnMouseDown(MouseEventArgs e)=>MouseDown?.Invoke(this,e);
  protected virtual void OnMouseUp(MouseEventArgs e)=>MouseUp?.Invoke(this,e);
  protected virtual void OnMouseEnter(EventArgs e)=>MouseEnter?.Invoke(this,e);
  protected virtual void OnMouseLeave(EventArgs e)=>MouseLeave?.Invoke(this,e);
  protected virtual void OnMouseWheel(MouseEventArgs e)=>MouseWheel?.Invoke(this,e);
  protected virtual void OnMouseCaptureChanged(EventArgs e) { }
  protected virtual void OnKeyDown(KeyEventArgs e)=>KeyDown?.Invoke(this,e);
  protected virtual void OnKeyUp(KeyEventArgs e)=>KeyUp?.Invoke(this,e);
  protected virtual void OnEnter(EventArgs e)=>Enter?.Invoke(this,e);
  protected virtual void OnLeave(EventArgs e)=>Leave?.Invoke(this,e);
  protected virtual void OnGotFocus(EventArgs e)=>GotFocus?.Invoke(this,e);
  protected virtual void OnLostFocus(EventArgs e)=>LostFocus?.Invoke(this,e);
  protected virtual void OnTextChanged(EventArgs e)=>TextChanged?.Invoke(this,e);
  protected virtual void OnFontChanged(EventArgs e) { }
  protected virtual void OnBackColorChanged(EventArgs e) { }
  protected virtual void OnEnabledChanged(EventArgs e)=>EnabledChanged?.Invoke(this,e);
  protected virtual void OnVisibleChanged(EventArgs e)=>VisibleChanged?.Invoke(this,e);
  protected virtual void OnHandleCreated(EventArgs e)=>HandleCreated?.Invoke(this,e);
  protected virtual void OnHandleDestroyed(EventArgs e) { }
  protected virtual void OnMove(EventArgs e)=>Move?.Invoke(this,e);
  protected virtual void OnSizeChanged(EventArgs e) { OnResize(e); SizeChanged?.Invoke(this,e); }
  protected virtual void OnResize(EventArgs e) { PerformLayout(); Resize?.Invoke(this,e); }
  protected virtual void OnPaint(PaintEventArgs e)=>Paint?.Invoke(this,e);
  protected virtual void OnPaintBackground(PaintEventArgs e) { var c=BackColor; if(c.A>0) using(var brush=new SolidBrush(c)) e.Graphics.FillRectangle(brush,ClientRectangle); }
  public event EventHandler Click,MouseEnter,MouseLeave,Enter,Leave,GotFocus,LostFocus,TextChanged,EnabledChanged,VisibleChanged,HandleCreated,Move,SizeChanged,Resize;
  public event MouseEventHandler MouseClick,MouseMove,MouseDown,MouseUp,MouseWheel; public event KeyEventHandler KeyDown,KeyUp; public event PaintEventHandler Paint; public event LayoutEventHandler Layout;
  public bool InvokeRequired=>!Avalonia.Threading.Dispatcher.UIThread.CheckAccess();
  public void BeginInvoke(Delegate action) { if(!IsHandleCreated) throw new InvalidOperationException("handle"); Avalonia.Threading.Dispatcher.UIThread.Post(()=>{ if(action is Action a) a(); else if(action is MethodInvoker m) m(); else action.DynamicInvoke(); }); }
  internal static TextFormatFlags Align(ContentAlignment a) {
   var f=TextFormatFlags.Default; int v=(int)a;
   if((v&0x222)!=0) f|=TextFormatFlags.HorizontalCenter; else if((v&0x444)!=0) f|=TextFormatFlags.Right;
   if((v&0x70)!=0) f|=TextFormatFlags.VerticalCenter; else if((v&0x700)!=0) f|=TextFormatFlags.Bottom; return f;
  }
 }

 public class ScrollableControl : Control { public virtual bool AutoScroll { get; set; } }
 public class Panel : ScrollableControl { public Panel() { SetStyle(ControlStyles.Selectable,false); TabStop=false; } protected override Size DefaultSize=>new(200,100); }
 public class Label : Control {
  public Label() { SetStyle(ControlStyles.Selectable,false); TabStop=false; Margin=new Padding(3,0,3,0); }
  protected override Size DefaultSize=>new(100,23);
  ContentAlignment align=ContentAlignment.TopLeft; public ContentAlignment TextAlign { get=>align; set { align=value; Invalidate(); } }
  public bool AutoEllipsis { get; set; } public bool UseMnemonic { get; set; }=true;
  public override Size GetPreferredSize(Size proposed) { var s=TextRenderer.MeasureText(Text,Font); return new Size(s.Width+Padding.Horizontal,Math.Max(s.Height,Font.Height)+Padding.Vertical); }
  protected Rectangle TextArea=>new(Padding.Left,Padding.Top,Width-Padding.Horizontal,Height-Padding.Vertical);
  protected TextFormatFlags Flags=>Align(align)|TextFormatFlags.NoPrefix|(AutoSize?0:TextFormatFlags.WordBreak)|(AutoEllipsis?TextFormatFlags.EndEllipsis:0);
  protected override void OnPaint(PaintEventArgs e) { TextRenderer.DrawText(e.Graphics,Text,Font,TextArea,Enabled?ForeColor:SystemColors.GrayText,Flags); base.OnPaint(e); }
 }
 public sealed class LinkLabelLinkClickedEventArgs : EventArgs { public MouseButtons Button { get; } internal LinkLabelLinkClickedEventArgs(MouseButtons button) { Button=button; } }
 public delegate void LinkLabelLinkClickedEventHandler(object sender,LinkLabelLinkClickedEventArgs e);
 public class LinkLabel : Label {
  bool hot; Color link=Color.Blue;
  public LinkLabel() { SetStyle(ControlStyles.Selectable,true); TabStop=true; }
  public Color LinkColor { get=>link; set { link=value; Invalidate(); } } public Color ActiveLinkColor { get; set; } public Color VisitedLinkColor { get; set; } public Color DisabledLinkColor { get; set; } public LinkBehavior LinkBehavior { get; set; }
  public event LinkLabelLinkClickedEventHandler LinkClicked;
  // Where the words are inside the label; only they take the hand cursor and the click.
  Rectangle Words {
   get {
    var r=TextArea; var s=TextRenderer.MeasureText(Text,Font,new Size(r.Width,0),Flags); var f=Flags;
    int x=(f&TextFormatFlags.Right)!=0?r.Right-s.Width:(f&TextFormatFlags.HorizontalCenter)!=0?r.X+(r.Width-s.Width)/2:r.X;
    int y=(f&TextFormatFlags.VerticalCenter)!=0?r.Y+(r.Height-s.Height)/2:(f&TextFormatFlags.Bottom)!=0?r.Bottom-s.Height:r.Y;
    return new Rectangle(x,y,s.Width,s.Height);
   }
  }
  protected override void OnMouseMove(MouseEventArgs e) { bool on=Enabled && Words.Contains(e.Location); Cursor=on?Cursors.Hand:Cursors.Default; if(on!=hot) { hot=on; Invalidate(); } base.OnMouseMove(e); }
  protected override void OnMouseLeave(EventArgs e) { if(hot) { hot=false; Invalidate(); } base.OnMouseLeave(e); }
  protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if(e.Button==MouseButtons.Left && Enabled && Words.Contains(e.Location)) LinkClicked?.Invoke(this,new(e.Button)); }
  protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if(e.KeyCode==Keys.Enter) { e.Handled=true; LinkClicked?.Invoke(this,new(MouseButtons.Left)); } }
  protected override bool IsInputKey(Keys keyData)=>keyData==Keys.Enter || base.IsInputKey(keyData);
  protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); } protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
  protected override void OnPaint(PaintEventArgs e) {
   Color ink=Enabled?link:DisabledLinkColor.IsEmpty?SystemColors.GrayText:DisabledLinkColor; TextRenderer.DrawText(e.Graphics,Text,Font,TextArea,ink,Flags);
   var t=Words; if(hot && Enabled && LinkBehavior!=LinkBehavior.NeverUnderline) using(var pen=new Pen(ink)) { int pad=Font.Height/6; e.Graphics.DrawLine(pen,t.X+pad,t.Bottom-2,t.Right-pad-1,t.Bottom-2); }
   if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics,t,ink,BackColor);
  }
 }
 public class ButtonBase : Control {
  protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); } protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
  public bool UseVisualStyleBackColor { get; set; }
 }
 public class CheckBox : ButtonBase {
  bool on; protected override Size DefaultSize=>new(104,24);
  public bool Checked { get=>on; set { if(on==value) return; on=value; OnCheckedChanged(EventArgs.Empty); Invalidate(); } }
  public event EventHandler CheckedChanged; protected virtual void OnCheckedChanged(EventArgs e)=>CheckedChanged?.Invoke(this,e);
  protected override void OnClick(EventArgs e) { if(e is MouseEventArgs m && m.Button!=MouseButtons.Left) return; Checked=!Checked; base.OnClick(e); }
  protected override void OnKeyUp(KeyEventArgs e) { if(e.KeyCode==Keys.Space) { OnClick(e); e.Handled=true; } base.OnKeyUp(e); }
 }
 public class ComboBox : Control { }
 public class ProgressBar : Control {
  int value,maximum=100; public ProgressBarStyle Style { get; set; } public int Minimum { get; set; }
  public int Maximum { get=>maximum; set { maximum=value; Invalidate(); } } public int Value { get=>value; set { this.value=Math.Max(Minimum,Math.Min(maximum,value)); Invalidate(); } }
 }
 // Typing (with the desktop's own input method) is done by a real text box the window lays over this one.
 public class TextBox : Control {
  protected override Size DefaultSize=>new(100,23);
  public bool Multiline { get; set; } public bool AcceptsReturn { get; set; } public bool WordWrap { get; set; }=true; public bool ReadOnly { get; set; } public ScrollBars ScrollBars { get; set; } public BorderStyle BorderStyle { get; set; } public int MaxLength { get; set; }
  public int SelectionStart { get; set; } public int SelectionLength { get; set; }
  internal string Cue; internal Avalonia.Controls.TextBox Native;
  protected override void OnTextChanged(EventArgs e) { if(Native!=null && (Native.Text ?? "")!=Text) Native.Text=Text; base.OnTextChanged(e); }
  public int PreferredHeight=>Font.Height+(BorderStyle==BorderStyle.None?0:7);
  public void ScrollToCaret() { if(Native!=null) Native.CaretIndex=SelectionStart; }
  public void AppendText(string more)=>Text+=more;
  public void Select(int start,int length) { SelectionStart=start; SelectionLength=length; if(Native!=null) { Native.SelectionStart=start; Native.SelectionEnd=start+length; } }
  public void SelectAll() { Select(0,Text.Length); }
  protected override bool IsInputKey(Keys keyData)=>keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down || (AcceptsReturn && Multiline && keyData==Keys.Enter) || base.IsInputKey(keyData);
  protected override void OnPaint(PaintEventArgs e) {
   base.OnPaint(e); if(Native!=null) return; // the picture-only form, for previews
   bool empty=Text.Length==0; TextRenderer.DrawText(e.Graphics,empty?Cue:Text,Font,new Rectangle(0,0,Width,Height),empty?SystemColors.GrayText:ForeColor,(Multiline && WordWrap?TextFormatFlags.WordBreak:0)|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
  }
 }

 public static class ControlPaint { public static void DrawFocusRectangle(Graphics g,Rectangle r,Color fore,Color back) { using var pen=new Pen(fore) { DashStyle=Drawing.Drawing2D.DashStyle.Dot }; g.DrawRectangle(pen,r.X,r.Y,r.Width-1,r.Height-1); } }
 public static class SystemInformation { public static bool HighContrast=>false; public static bool UIEffectsEnabled=>true; public static int VerticalScrollBarWidth=>17; }
 public sealed class Timer : Component {
  readonly Avalonia.Threading.DispatcherTimer clock=new(Avalonia.Threading.DispatcherPriority.Normal); public event EventHandler Tick; public object Tag { get; set; }
  public Timer() { clock.Tick+=(_,_)=>Tick?.Invoke(this,EventArgs.Empty); Interval=100; }
  public int Interval { get=>(int)clock.Interval.TotalMilliseconds; set=>clock.Interval=TimeSpan.FromMilliseconds(value); }
  public bool Enabled { get=>clock.IsEnabled; set=>clock.IsEnabled=value; }
  public void Start()=>clock.Start(); public void Stop()=>clock.Stop();
  protected override void Dispose(bool disposing) { clock.Stop(); base.Dispose(disposing); }
 }
 public sealed class ToolTip : Component {
  static readonly List<ToolTip> all=new(); readonly Dictionary<Control,string> texts=new();
  public int InitialDelay { get; set; }=500; public int AutoPopDelay { get; set; }=5000; public int ReshowDelay { get; set; } public bool ShowAlways { get; set; }
  public ToolTip() { all.Add(this); }
  public void SetToolTip(Control c,string text) { if(texts.GetValueOrDefault(c)==text) return; if(String.IsNullOrEmpty(text)) texts.Remove(c); else texts[c]=text; c.Root()?.TipChanged(c); }
  public void Show(string text,Control c,int x,int y,int duration)=>c.Root()?.ShowTip(text,c.InRoot(new Point(x,y)),duration);
  public void Hide(Control c)=>c.Root()?.HideTip();
  internal static (string Text,int Delay,int Stay) For(Control c) { foreach(var t in all) if(t.texts.TryGetValue(c,out var s)) return (s,t.InitialDelay,t.AutoPopDelay); return (null,0,0); }
  internal static void Forget(Control c) { foreach(var t in all) t.texts.Remove(c); }
  protected override void Dispose(bool disposing) { all.Remove(this); base.Dispose(disposing); }
 }
}
