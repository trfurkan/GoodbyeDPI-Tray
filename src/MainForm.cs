using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.ServiceProcess;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GoodbyeTray {
 class SoftButton : Control, IButtonControl {
  internal Color Fill, Ink, Edge;
  internal string Glyph;
  // Drawn in place of a line glyph when set, e.g. the selected theme's color swatch.
  internal Image GlyphImage;
  // The theme to draw as a color swatch, drawn as shapes so its edge stays smooth (a small bitmap came out jagged).
  internal string SwatchMode;
  // The language whose round flag to draw, as shapes for the same reason.
  internal string FlagCode;
  bool hovered,pressed,spinning;
  // Draws only the glyph, centered; Text stays for screen readers and the tooltip.
  internal bool IconOnly;
  // Fully round instead of the usual rounded rectangle (the header's language and theme buttons).
  internal bool Circle;
  internal static readonly string IconFamily=Array.Exists(FontFamily.Families,f=>f.Name=="Segoe Fluent Icons")?"Segoe Fluent Icons":"Segoe MDL2 Assets";
  // A select field: the text sits on the left and a small arrow on the right (the profile and DNS pickers).
  internal bool Chevron;
  // Corner radius in pixels; 0 keeps the default soft corner.
  internal int Corner;
  Tween flash;
  // While an operation runs the glyph turns into a spinning arc.
  internal bool Spinning { get { return spinning; } set { if(spinning==value) return; spinning=value; Motion.Loop(this,value); Invalidate(); } }
  // A green edge that fades out: the change this control made has been applied.
  internal void Flash() { if(flash==null) flash=new Tween(this,0); flash.Jump(1); flash.To(0,1100); }
  // 0 rest, 12 hover, 25 pressed: how far the fill leans toward the ink color. Press also sinks the button by up to 2 px.
  readonly Tween tint,sink;
  // Glyph motion: "draw" replays the power arc on hover, "turn" spins the restart arrow once per click.
  // Both run only on hover or click, so an idle window costs nothing.
  readonly Tween draw,turn;
  float HoverAmount { get { return Math.Max(0,Math.Min(1,tint.Value/12f)); } }
  // WinForms raises Click for every mouse button; only the left one presses.
  protected override void OnClick(EventArgs e) { var mouse=e as MouseEventArgs; if(mouse!=null && mouse.Button!=MouseButtons.Left) return; if(Glyph=="restart") { turn.Jump(0); turn.To(1,650); } base.OnClick(e); }
  void Ease() { tint.To(Enabled && pressed?25:Enabled && hovered?12:0,pressed?70:160); sink.To(Enabled && pressed?1:0,pressed?70:220); }
  public DialogResult DialogResult { get; set; }
  public void NotifyDefault(bool value) { Invalidate(); }
  public void PerformClick() { if(Enabled && Visible) OnClick(EventArgs.Empty); }
  public SoftButton() { SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable|ControlStyles.StandardClick,true); Cursor=Cursors.Hand; Height=40; TabStop=true; AccessibleRole=AccessibleRole.PushButton; tint=new Tween(this,0); sink=new Tween(this,0); draw=new Tween(this,1); turn=new Tween(this,0); }
  protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(BackColor); }
  protected override void OnMouseEnter(EventArgs e) { hovered=true; Ease(); if(Glyph=="power" && Enabled) { draw.Jump(0.15f); draw.To(1,520); } base.OnMouseEnter(e); }
  protected override void OnMouseLeave(EventArgs e) { hovered=false; pressed=false; Ease(); base.OnMouseLeave(e); }
  protected override void OnMouseDown(MouseEventArgs e) { if(e.Button==MouseButtons.Left) { pressed=true; Focus(); Ease(); } base.OnMouseDown(e); }
  protected override void OnMouseUp(MouseEventArgs e) { pressed=false; Ease(); base.OnMouseUp(e); }
  protected override void OnKeyDown(KeyEventArgs e) { if(e.KeyCode==Keys.Space) { pressed=true; Ease(); e.Handled=true; } base.OnKeyDown(e); }
  protected override void OnKeyUp(KeyEventArgs e) { if(e.KeyCode==Keys.Space && pressed) { pressed=false; PerformClick(); Ease(); e.Handled=true; } base.OnKeyUp(e); }
  protected override bool ProcessDialogKey(Keys keyData) { if(keyData==Keys.Enter) { PerformClick(); return true; } return base.ProcessDialogKey(keyData); }
  protected override void OnLostFocus(EventArgs e) { pressed=false; Ease(); base.OnLostFocus(e); }
  protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
  protected override void OnEnabledChanged(EventArgs e) { if(!Enabled) { hovered=pressed=false; } Ease(); Invalidate(); base.OnEnabledChanged(e); }
  protected override void OnPaint(PaintEventArgs e) {
   e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
   var bounds=new Rectangle(1,1,Width-3,Height-3);
   if(bounds.Width<2 || bounds.Height<2) return;
   Color paint=Motion.Mix(Fill,Ink,Enabled?tint.Value/100f:0);
   float inset=sink.Value*1.5f;
   using(var path=RoundF(new RectangleF(bounds.X+inset,bounds.Y+inset,bounds.Width-inset*2,bounds.Height-inset*2),Circle?Math.Min(bounds.Width,bounds.Height)-inset*2:Corner>0?Math.Min(Corner*2,Math.Min(bounds.Width,bounds.Height)):Math.Min(16,Math.Min(bounds.Width,bounds.Height)))) using(var fill=new SolidBrush(paint)) using(var pen=new Pen(Edge==Fill?paint:Edge)) {
    e.Graphics.FillPath(fill,path); e.Graphics.DrawPath(pen,path); // a borderless button keeps its edge in its own fill
   }
   Color ink=Enabled?Ink:Color.FromArgb((Ink.R+Fill.R)/2,(Ink.G+Fill.G)/2,(Ink.B+Fill.B)/2);
   var textBounds=ClientRectangle;
   if(!String.IsNullOrEmpty(Glyph)) {
    int textWidth=TextRenderer.MeasureText(Text,Font).Width; int x=IconOnly?(Width-18)/2:Math.Max(12,(Width-textWidth-(Glyph.StartsWith("ch:",StringComparison.Ordinal)?22:28))/2),y=(Height-18)/2;
    var saved=e.Graphics.Save(); e.Graphics.TranslateTransform(x,y);
    using(var pen=new Pen(ink,IconOnly?2f:1.7f)) {
     pen.StartCap=pen.EndCap=LineCap.Round; pen.LineJoin=LineJoin.Round;
     if(Glyph.StartsWith("ch:",StringComparison.Ordinal)) {
      e.Graphics.Restore(saved); saved=e.Graphics.Save();
      { var icon=Fonts.Get(IconFamily,12f,GraphicsUnit.Point); TextRenderer.DrawText(e.Graphics,Glyph.Substring(3),icon,new Rectangle(x-1,y-1,20,20),ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix); }
     }
     else if(spinning) {
      // A faint ring with an accent arc that turns and breathes (grows and shrinks) while the work runs.
      float a=Motion.Enabled?(Motion.Now%900)/900f*360:0, sweep=Motion.Enabled?70+60*(float)Math.Sin(Motion.Now/320.0):110;
      Color arcInk=SystemInformation.HighContrast?ink:AppPalette.Accent;
      using(var track=new Pen(Color.FromArgb(50,ink),2f)) e.Graphics.DrawEllipse(track,1,1,16,16); using(var arc=new Pen(arcInk,2.4f) { StartCap=LineCap.Round,EndCap=LineCap.Round }) e.Graphics.DrawArc(arc,1,1,16,16,a,sweep);
     }
     else if(Glyph=="restart") {
      // Leans a quarter turn on hover and spins a full turn when clicked.
      float angle=HoverAmount*90+Motion.EaseInOut(turn.Value)*360;
      e.Graphics.TranslateTransform(9,9); e.Graphics.RotateTransform(angle); e.Graphics.TranslateTransform(-9,-9);
      e.Graphics.DrawArc(pen,2,2,14,14,-60,300); e.Graphics.DrawLines(pen,new[]{new Point(10,0),new Point(14,2),new Point(11,5)});
     }
     else if(Glyph=="trash") { e.Graphics.DrawLine(pen,2,4,16,4); e.Graphics.DrawRectangle(pen,6,1,6,3); e.Graphics.DrawLines(pen,new[]{new Point(4,5),new Point(5,17),new Point(13,17),new Point(14,5)}); e.Graphics.DrawLine(pen,8,7,8,14); e.Graphics.DrawLine(pen,11,7,11,14); }
     else if(Glyph=="console") { e.Graphics.DrawLines(pen,new[]{new Point(2,3),new Point(8,9),new Point(2,15)}); e.Graphics.DrawLine(pen,10,15,17,15); }
     else if(SwatchMode!=null) { e.Graphics.SmoothingMode=SmoothingMode.AntiAlias; MainForm.DrawSwatch(e.Graphics,new RectangleF(1,1,16,16),SwatchMode); }
     else if(FlagCode!=null) { e.Graphics.SmoothingMode=SmoothingMode.AntiAlias; L.DrawFlag(e.Graphics,new RectangleF(1,1,16,16),FlagCode); }
     else if(GlyphImage!=null) e.Graphics.DrawImage(GlyphImage,1,1,16,16);
     else if(Glyph=="power") {
      // On hover the ring redraws itself from the top and the stem drops in after it.
      float t=Motion.EaseOut(draw.Value);
      e.Graphics.DrawArc(pen,1.5f,2.5f,15,15,-50,280*t); e.Graphics.DrawLine(pen,9,0.5f+(1-t)*4,9,8);
     }
     else if(Glyph=="search") { e.Graphics.DrawEllipse(pen,1,1,12,12); e.Graphics.DrawLine(pen,11.5f,11.5f,17,17); }
     else if(Glyph=="down") e.Graphics.DrawLines(pen,new[]{new Point(3,6),new Point(9,12),new Point(15,6)});
     else if(Glyph=="up") e.Graphics.DrawLines(pen,new[]{new Point(3,12),new Point(9,6),new Point(15,12)});
     else if(Glyph=="back") { e.Graphics.DrawLines(pen,new[]{new Point(8,3),new Point(2,9),new Point(8,15)}); e.Graphics.DrawLine(pen,2,9,17,9); }
     else if(Glyph=="list") { for(int row=0;row<3;row++) { e.Graphics.DrawLine(pen,2,3+row*6,3,3+row*6); e.Graphics.DrawLine(pen,7,3+row*6,17,3+row*6); } }
     else if(Glyph=="wand") { e.Graphics.DrawLine(pen,2,16,11,7); e.Graphics.DrawLine(pen,13,1,13,5); e.Graphics.DrawLine(pen,11,3,15,3); e.Graphics.DrawLine(pen,16.5f,8,16.5f,11); e.Graphics.DrawLine(pen,15,9.5f,18,9.5f); e.Graphics.DrawLine(pen,6,2,6,4); e.Graphics.DrawLine(pen,5,3,7,3); }
     else if(Glyph=="pause") {
      // The bars step apart and shorten a little on hover, like a breath held.
      float h=HoverAmount; e.Graphics.DrawLine(pen,6-h*1.2f,2+h*2,6-h*1.2f,16-h*2); e.Graphics.DrawLine(pen,12+h*1.2f,2+h*2,12+h*1.2f,16-h*2);
     }
     else if(Glyph=="bug") { e.Graphics.DrawEllipse(pen,5,5,8,11); e.Graphics.DrawArc(pen,6,1,6,6,180,180); e.Graphics.DrawLine(pen,9,8,9,16); for(int leg=0;leg<3;leg++) { float ly=7+leg*3.5f; e.Graphics.DrawLine(pen,5,ly,1.5f,ly-1+leg); e.Graphics.DrawLine(pen,13,ly,16.5f,ly-1+leg); } }
     else if(Glyph=="info") { e.Graphics.DrawEllipse(pen,1,1,16,16); e.Graphics.DrawLine(pen,9,8,9,13); using(var dot=new SolidBrush(ink)) e.Graphics.FillEllipse(dot,7.9f,4.2f,2.2f,2.2f); }
     else if(Glyph=="link") {
      // Two chain links crossing at 45 degrees: the site list.
      foreach(var c in new[]{new PointF(5.9f,12.1f),new PointF(12.1f,5.9f)}) {
       var state=e.Graphics.Save(); e.Graphics.TranslateTransform(c.X,c.Y); e.Graphics.RotateTransform(-45);
       using(var path=new GraphicsPath()) { float w=12.5f,h=7f; path.AddArc(-w/2,-h/2,h,h,90,180); path.AddArc(w/2-h,-h/2,h,h,270,180); path.CloseFigure(); e.Graphics.DrawPath(pen,path); }
       e.Graphics.Restore(state);
      }
     }     else if(Glyph=="globe") { e.Graphics.DrawEllipse(pen,1,1,16,16); e.Graphics.DrawEllipse(pen,5.5f,1,7,16); e.Graphics.DrawLine(pen,1,9,17,9); }
     else { e.Graphics.DrawLines(pen,new[]{new Point(12,1),new Point(9,4),new Point(12,7),new Point(16,4),new Point(16,9),new Point(12,11),new Point(9,10),new Point(3,17),new Point(0,14),new Point(7,7),new Point(7,3),new Point(12,1)}); }
    }
    e.Graphics.Restore(saved); int gap=Glyph.StartsWith("ch:",StringComparison.Ordinal)?22:26; textBounds=new Rectangle(x+gap,0,Math.Max(1,Width-x-gap-8),Height);
   }
   if(Chevron && String.IsNullOrEmpty(Glyph)) {
    int pad=(int)Math.Round(14*DeviceDpi/96f), cx=Width-pad-5, cy=Height/2;
    TextRenderer.DrawText(e.Graphics,Text,Font,new Rectangle(pad,0,Math.Max(1,Width-pad*2-16),Height),ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
    using(var arrow=new Pen(Color.FromArgb(200,ink),1.7f) { StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round }) e.Graphics.DrawLines(arrow,new[]{new PointF(cx-4.5f,cy-2),new PointF(cx,cy+2.5f),new PointF(cx+4.5f,cy-2)});
   }
   else if(!IconOnly || String.IsNullOrEmpty(Glyph)) TextRenderer.DrawText(e.Graphics,Text,Font,textBounds,ink,(String.IsNullOrEmpty(Glyph)?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left)|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
   if(flash!=null && flash.Value>0.01f) using(var path=RoundF(new RectangleF(1.5f,1.5f,Width-4,Height-4),Circle?Math.Min(Width-4,Height-4):Math.Min(16,Math.Min(Width-4,Height-4)))) using(var glow=new Pen(Color.FromArgb((int)(230*flash.Value),StatusLabel.Green),2.4f)) e.Graphics.DrawPath(glow,path);
   if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(8,8,Width-16,Height-16),Ink,Fill);
  }
  internal static GraphicsPath RoundF(RectangleF r,float diameter) {
   var path=new GraphicsPath(); path.AddArc(r.X,r.Y,diameter,diameter,180,90); path.AddArc(r.Right-diameter,r.Y,diameter,diameter,270,90); path.AddArc(r.Right-diameter,r.Bottom-diameter,diameter,diameter,0,90); path.AddArc(r.X,r.Bottom-diameter,diameter,diameter,90,90); path.CloseFigure(); return path;
  }
  internal static GraphicsPath Round(Rectangle r,int diameter) {
   var path=new GraphicsPath(); path.AddArc(r.X,r.Y,diameter,diameter,180,90); path.AddArc(r.Right-diameter,r.Y,diameter,diameter,270,90); path.AddArc(r.Right-diameter,r.Bottom-diameter,diameter,diameter,0,90); path.AddArc(r.X,r.Bottom-diameter,diameter,diameter,90,90); path.CloseFigure(); return path;
  }
 }
 class SoftPanel : Panel {
  internal Color Fill,Edge;
  public SoftPanel() { SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true); Padding=new Padding(22); }
  protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Invalidate(); }
  protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(BackColor); }
  protected override void OnPaint(PaintEventArgs e) {
   base.OnPaint(e); e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
   if(Width<4 || Height<4) return;
   using(var path=SoftButton.Round(new Rectangle(1,1,Width-3,Height-3),Math.Min(24,Math.Min(Width-3,Height-3)))) using(var brush=new SolidBrush(Fill)) using(var pen=new Pen(Edge)) { e.Graphics.FillPath(brush,path); e.Graphics.DrawPath(pen,path); }
  }
 }
 class ProfilePicker : SoftButton {
  public readonly List<string> Items=new List<string>();
  readonly ContextMenuStrip menu=new ContextMenuStrip { ShowImageMargin=false,ShowCheckMargin=true,DropShadowEnabled=true };
  // An optional action under the choices, set apart by a line (the profile list uses it for "find a profile").
  internal string ExtraText,ExtraHint; internal Action Extra; internal Func<bool> ExtraEnabled;
  // Hover text for the choice at a position, shown on the menu rows and on the picker for the selected one.
  internal Func<int,string> Describe;
  readonly ToolTip tip=new ToolTip { AutoPopDelay=20000,InitialDelay=400,ReshowDelay=200 };
  internal void RefreshTip() { tip.SetToolTip(this,Describe!=null && selected>=0?Describe(selected):null); }
  int selected=-1;
  internal event EventHandler SelectedIndexChanged;
  // Only a choice the user makes in the menu; setting SelectedIndex from code does not raise it.
  internal event EventHandler Picked;
  public int SelectedIndex {
   get { return selected; }
   set { if(value < -1 || value>=Items.Count) throw new ArgumentOutOfRangeException("value"); if(selected==value) return; selected=value; Text=value<0?L.T("Profil seç  ▾").TrimEnd(' ','▾'):Items[value]; RefreshTip(); if(SelectedIndexChanged!=null) SelectedIndexChanged(this,EventArgs.Empty); Invalidate(); }
  }
  public ProfilePicker() { Click+=delegate { OpenMenu(); }; AccessibleName=L.T("Bağlantı profili"); Chevron=true; }
  void OpenMenu() {
   if(IsDisposed || Disposing || !Enabled || menu.Visible) return;
   // The owner keeps the menu alive until disposal. Closed runs before all
   // WinForms dismissal/focus processing has finished; do not dispose there.
   while(menu.Items.Count>0) { var old=menu.Items[0]; menu.Items.RemoveAt(0); old.Dispose(); }
   // The menu is as wide as the picker, with roomy rows and rounded corners.
   int width=Math.Max((int)Math.Round(Width*96f/DeviceDpi),220); // Prepare takes it at 100 %
   for(int i=0;i<Items.Count;i++) { int index=i; var item=new ToolStripMenuItem(Items[i]) { Checked=i==selected,ToolTipText=Describe==null?null:Describe(i) }; item.Click+=delegate { SelectedIndex=index; if(Picked!=null) Picked(this,EventArgs.Empty); }; menu.Items.Add(item); }
   if(Extra!=null) {
    menu.Items.Add(new ToolStripSeparator());
    // The action under the choices gets a magnifier and the accent color instead of a check.
    var extra=new ToolStripMenuItem(ExtraText) { Tag="accent",AccessibleDescription=ExtraHint,Enabled=ExtraEnabled==null || ExtraEnabled() };
    extra.Click+=delegate { BeginInvoke(Extra); }; menu.Items.Add(extra);
   }
   // The menu card takes the picker's own surface so it reads as part of it, in the look the other menus share.
   MenuRenderer.Prepare(menu,Fill,Ink,Edge,width);
   menu.ShowItemToolTips=Describe!=null;
   menu.Show(this,new Point(0,Height+4));
  }
  protected override bool ProcessCmdKey(ref Message msg,Keys keyData) { if(Enabled && (keyData==Keys.Down || keyData==(Keys.Alt|Keys.Down))) { OpenMenu(); return true; } return base.ProcessCmdKey(ref msg,keyData); }

  protected override void Dispose(bool disposing) { if(disposing) { menu.Dispose(); tip.Dispose(); } base.Dispose(disposing); }
 }
 class NoticeView : Control {
  int offset,contentHeight,dragY,dragOffset; bool dragging;
  internal Color ThumbColor,EdgeColor;
  const TextFormatFlags Flags=TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl;
  public NoticeView() { SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true); TabStop=true; AccessibleRole=AccessibleRole.Text; }
  int ViewHeight { get { return Math.Max(1,Height-24); } }
  int Limit { get { return Math.Max(0,contentHeight-ViewHeight); } }
  void Measure() { contentHeight=TextRenderer.MeasureText(Text,Font,new Size(Math.Max(1,Width-44),Int32.MaxValue),Flags).Height; offset=Math.Min(offset,Limit); }
  Rectangle Thumb { get { int track=Math.Max(1,Height-16),h=Math.Min(track,Math.Max(28,track*ViewHeight/Math.Max(1,contentHeight))); return new Rectangle(Width-13,8+(track-h)*offset/Math.Max(1,Limit),5,h); } }
  void ScrollTo(int value) { offset=Math.Max(0,Math.Min(Limit,value)); Invalidate(); }
  internal void ScrollToEnd() { ScrollTo(Limit); }
  internal void ScrollToTop() { ScrollTo(0); }
  protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Measure(); Invalidate(); }
  protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Measure(); Invalidate(); }
  protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Measure(); }
  protected override void OnPaint(PaintEventArgs e) {
   e.Graphics.Clear(BackColor); using(var pen=new Pen(EdgeColor)) e.Graphics.DrawRectangle(pen,0,0,Width-1,Height-1);
   var saved=e.Graphics.Save(); e.Graphics.SetClip(new Rectangle(12,12,Math.Max(1,Width-44),ViewHeight));
   TextRenderer.DrawText(e.Graphics,Text,Font,new Rectangle(12,12-offset,Math.Max(1,Width-44),Math.Max(contentHeight,ViewHeight)),ForeColor,Flags|TextFormatFlags.PreserveGraphicsClipping); e.Graphics.Restore(saved);
   if(Limit>0) { e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias; using(var path=SoftButton.Round(Thumb,5)) using(var brush=new SolidBrush(ThumbColor)) e.Graphics.FillPath(brush,path); }
   if(Focused && FocusFrame) ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(3,3,Width-6,Height-6),ForeColor,BackColor);
  }
  // The installer's notice keeps the keyboard focus frame; read-only viewers like the console do not need it.
  internal bool FocusFrame=true;
  protected override void OnMouseWheel(MouseEventArgs e) { ScrollTo(offset-e.Delta/120*Font.Height*3); base.OnMouseWheel(e); }
  protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if(e.Button!=MouseButtons.Left || Limit==0 || e.X<Width-22) return; if(Thumb.Contains(e.Location)) { dragging=true; dragY=e.Y; dragOffset=offset; Capture=true; } else ScrollTo(offset+(e.Y<Thumb.Top?-ViewHeight:ViewHeight)); }
  protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if(dragging) ScrollTo(dragOffset+(e.Y-dragY)*Limit/Math.Max(1,Height-16-Thumb.Height)); }
  protected override void OnMouseUp(MouseEventArgs e) { dragging=false; Capture=false; base.OnMouseUp(e); }
  protected override void OnMouseCaptureChanged(EventArgs e) { if(!Capture) dragging=false; base.OnMouseCaptureChanged(e); }
  protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
  protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
  protected override bool IsInputKey(Keys keyData) { return keyData==Keys.Up || keyData==Keys.Down || keyData==Keys.Home || keyData==Keys.End || keyData==Keys.PageUp || keyData==Keys.PageDown || base.IsInputKey(keyData); }
  protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if(e.KeyCode==Keys.Down) ScrollTo(offset+Font.Height); else if(e.KeyCode==Keys.Up) ScrollTo(offset-Font.Height); else if(e.KeyCode==Keys.PageDown) ScrollTo(offset+ViewHeight); else if(e.KeyCode==Keys.PageUp) ScrollTo(offset-ViewHeight); else if(e.KeyCode==Keys.Home) ScrollTo(0); else if(e.KeyCode==Keys.End) ScrollTo(Limit); else if(e.Control && e.KeyCode==Keys.C) { try { if(Text.Length>0) Clipboard.SetText(Text); } catch(System.Runtime.InteropServices.ExternalException) {} } else return; e.Handled=true; e.SuppressKeyPress=true; }
 }
 class BufferedLayout : TableLayoutPanel { public BufferedLayout() { DoubleBuffered=true; } }
 // Lets the mouse through to the window beneath, so empty parts of the title bar act as the caption.
 class HitThroughFlow : FlowLayoutPanel { protected override void WndProc(ref Message m) { if(m.Msg==0x84) { m.Result=(IntPtr)(-1); return; } base.WndProc(ref m); } }
 // The app's title bar: the icon and name painted on the left; the window answers hit tests on it as the caption.
 class TitleBar : Panel {
  public TitleBar() { SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true); }
  protected override void WndProc(ref Message m) { if(m.Msg==0x84) { m.Result=(IntPtr)(-1); return; } base.WndProc(ref m); }
  protected override void OnPaint(PaintEventArgs e) {
   base.OnPaint(e);
   int size=(int)Math.Round(18*DeviceDpi/96f), x=(int)Math.Round(14*DeviceDpi/96f);
   e.Graphics.InterpolationMode=InterpolationMode.HighQualityBicubic; e.Graphics.DrawImage(Program.Logo(size),x,(Height-size)/2,size,size);
   TextRenderer.DrawText(e.Graphics,"GoodbyeDPI",Font,new Rectangle(x+size+8,0,Math.Max(1,Width/2),Height),ForeColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
  }
 }
 // Minimize, maximize/restore and close, drawn like Windows' own caption buttons; close turns red under the mouse.
 class CaptionButton : Control {
  internal enum Kind { Minimize, Maximize, Close }
  readonly Kind kind; bool hot,down,restore;
  internal bool Restore { get { return restore; } set { if(restore==value) return; restore=value; AccessibleName=Caption(); Invalidate(); } }
  public CaptionButton(Kind kind) {
   this.kind=kind; SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
   Size=new Size(46,40); Margin=Padding.Empty; TabStop=false; AccessibleRole=AccessibleRole.PushButton; AccessibleName=Caption();
  }
  string Caption() { return kind==Kind.Close?L.T("Kapat"):kind==Kind.Minimize?L.T("Simge durumuna küçült"):restore?L.T("Önceki boyutuna getir"):L.T("Ekranı kapla"); }
  // The maximize button lets hit tests through to the window, which reports it to Windows as the maximize button
  // (so Windows 11 shows its snap layouts on hover) and drives its hover and press look from the non-client messages.
  internal bool HitThrough;
  internal void SetHot(bool value) { if(hot==value) return; hot=value; if(!value) down=false; Invalidate(); }
  internal void SetDown(bool value) { if(down==value) return; down=value; Invalidate(); }
  internal bool IsDown { get { return down; } }
  protected override void WndProc(ref Message m) { if(HitThrough && m.Msg==0x84) { m.Result=(IntPtr)(-1); return; } base.WndProc(ref m); }
  protected override void OnMouseEnter(EventArgs e) { hot=true; Invalidate(); base.OnMouseEnter(e); }
  protected override void OnMouseLeave(EventArgs e) { hot=down=false; Invalidate(); base.OnMouseLeave(e); }
  protected override void OnMouseDown(MouseEventArgs e) { if(e.Button==MouseButtons.Left) { down=true; Invalidate(); } base.OnMouseDown(e); }
  protected override void OnMouseUp(MouseEventArgs e) { down=false; Invalidate(); base.OnMouseUp(e); }
  protected override void OnClick(EventArgs e) { var mouse=e as MouseEventArgs; if(mouse!=null && mouse.Button!=MouseButtons.Left) return; base.OnClick(e); }
  protected override void OnPaint(PaintEventArgs e) {
   var g=e.Graphics; bool close=kind==Kind.Close && !SystemInformation.HighContrast;
   Color fill=!hot?BackColor:close?(down?Color.FromArgb(148,20,18):Color.FromArgb(196,43,28)):Motion.Mix(BackColor,ForeColor,down?0.16f:0.09f);
   g.Clear(fill);
   Color ink=hot && close?Color.White:ForeColor; float s=DeviceDpi/96f; int half=(int)Math.Round(5*s), cx=Width/2, cy=Height/2;
   using(var pen=new Pen(ink,Math.Max(1,s))) {
    if(kind==Kind.Minimize) g.DrawLine(pen,cx-half,cy,cx+half,cy);
    else if(kind==Kind.Close) { g.SmoothingMode=SmoothingMode.AntiAlias; g.DrawLine(pen,cx-half,cy-half,cx+half,cy+half); g.DrawLine(pen,cx+half,cy-half,cx-half,cy+half); }
    else if(!restore) g.DrawRectangle(pen,cx-half,cy-half,half*2,half*2);
    else { int o=(int)Math.Round(2*s); g.DrawRectangle(pen,cx-half,cy-half+o,half*2-o,half*2-o); g.DrawLines(pen,new[]{new Point(cx-half+o,cy-half+o),new Point(cx-half+o,cy-half),new Point(cx+half,cy-half),new Point(cx+half,cy+half-o),new Point(cx+half-o,cy+half-o)}); }
   }
  }
 }
 partial class MainForm : Form {
  internal const string RevealEvent=@"Local\GoodbyeDPI.Tray.Reveal";
  readonly NotifyIcon tray;
  readonly ToolStripMenuItem trayToggle;
  readonly AppCommands commands;
  int refreshTicks;
  readonly EventWaitHandle reveal;
  readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
  readonly StatusLabel status=new StatusLabel();
  readonly Label pending=new Label();
  // Lines whose text changes as the app works: each new text fades in instead of being swapped in one frame.
  readonly HintLabel detail=new HintLabel(), notice=new HintLabel();
  readonly HintLabel hint=new HintLabel(), dnsHelp=new HintLabel();
  readonly ProfilePicker profiles=new ProfilePicker();
  // The picker lists a motor's profiles in display order, so its position maps to an id through MotorProfiles.
  int SelectedProfile { get { return profiles.SelectedIndex<0?-1:Program.MotorProfiles(0)[profiles.SelectedIndex]; } }
  void SelectProfile(int id) { profiles.SelectedIndex=Array.IndexOf(Program.MotorProfiles(id),id); }
  readonly CheckBox startup=new ThemeCheckBox(), engineStartup=new ThemeCheckBox(), quicBlock=new ThemeCheckBox(), sitesOnly=new ThemeCheckBox();
  readonly ProfilePicker dnsServer=new ProfilePicker();


  readonly SessionPill toggle=new SessionPill();
  readonly SoftButton restart=new SoftButton(), consoleButton=new SoftButton(), reportButton=new SoftButton();
  // The version is plain text; the About link next to it opens the details and the download.
  readonly Label versionLink=new Label();
  readonly LinkLabel aboutLink=new LinkLabel(); readonly LinkLabel blogLink=new LinkLabel();
  TableLayoutPanel actionRow;
  readonly TitleBar titleBar=new TitleBar();
  readonly CaptionButton minimizeButton=new CaptionButton(CaptionButton.Kind.Minimize), maximizeButton=new CaptionButton(CaptionButton.Kind.Maximize), closeButton=new CaptionButton(CaptionButton.Kind.Close);
  // Windows' caption becomes part of the window: the frame's top is removed when its size is computed and the strip
  // under the app's own title bar answers hit tests as caption or top edge. Left, right and bottom stay native frame.
  [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
  [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsZoomed(IntPtr window);
  [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,int flags);
  protected override void WndProc(ref Message m) {
   if(m.Msg==0x83 && m.WParam!=IntPtr.Zero) { // WM_NCCALCSIZE
    int top=System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam,4); base.WndProc(ref m);
    // Maximized, the window reaches past the screen by the frame's thickness; keep the title bar on screen.
    int frame=IsZoomed(m.HWnd)?GetSystemMetrics(33)+GetSystemMetrics(92):0; // SM_CYFRAME, SM_CXPADDEDBORDER
    System.Runtime.InteropServices.Marshal.WriteInt32(m.LParam,4,top+frame); return;
   }
   if(m.Msg==0x84) { // WM_NCHITTEST
    base.WndProc(ref m);
    if(m.Result==(IntPtr)1) {
     long value=m.LParam.ToInt64(); var point=PointToClient(new Point(unchecked((short)value),unchecked((short)(value>>16))));
     if(maximizeButton.Visible && RectangleToClient(maximizeButton.RectangleToScreen(maximizeButton.ClientRectangle)).Contains(point)) { m.Result=(IntPtr)9; return; } // HTMAXBUTTON
     int edge=Math.Max(4,(int)Math.Round(6*DeviceDpi/96f));
     if(point.Y<edge && WindowState!=FormWindowState.Maximized) m.Result=(IntPtr)(point.X<edge*2?13:point.X>=ClientSize.Width-edge*2?14:12); // HTTOPLEFT, HTTOPRIGHT, HTTOP
     else if(point.Y<titleBar.Height) m.Result=(IntPtr)2; // HTCAPTION
    }
    return;
   }
   // The maximize button's own mouse handling, as non-client messages (see CaptionButton.HitThrough).
   bool onMaximize=m.WParam==(IntPtr)9;
   if(m.Msg==0xA0) { maximizeButton.SetHot(onMaximize); if(onMaximize) TrackLeave(); } // WM_NCMOUSEMOVE
   else if(m.Msg==0x2A2) maximizeButton.SetHot(false); // WM_NCMOUSELEAVE
   else if(onMaximize && m.Msg==0xA1) { maximizeButton.SetDown(true); m.Result=IntPtr.Zero; return; } // WM_NCLBUTTONDOWN
   else if(onMaximize && m.Msg==0xA2) { bool pressed=maximizeButton.IsDown; maximizeButton.SetDown(false); if(pressed) WindowState=WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized; m.Result=IntPtr.Zero; return; } // WM_NCLBUTTONUP
   else if(onMaximize && m.Msg==0xA3) { m.Result=IntPtr.Zero; return; } // WM_NCLBUTTONDBLCLK
   base.WndProc(ref m);
  }
  [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct TrackMouse { public int Size,Flags; public IntPtr Window; public int Hover; }
  [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool TrackMouseEvent(ref TrackMouse track);
  void TrackLeave() { var track=new TrackMouse { Size=System.Runtime.InteropServices.Marshal.SizeOf(typeof(TrackMouse)),Flags=0x12,Window=Handle }; TrackMouseEvent(ref track); } // TME_LEAVE|TME_NONCLIENT
  // The pill's frame is the page color on the card; its main part takes the state color (see SessionPill).
  void PaintActionGroup() {
   bool contrast=SystemInformation.HighContrast;
   toggle.Host=surface; toggle.BackColor=surface; toggle.Frame=background; toggle.Edge=border; toggle.Ink=foreground; toggle.Muted=secondary;
   toggle.Accent=contrast?foreground:AppPalette.Accent; toggle.AccentInk=contrast?background:AppPalette.AccentInk;
   toggle.Retheme();
  }
  // "v1.10.0 · güncel" in the footer; a new release turns it into the accent-colored download link.
  void ShowVersion() {
   string state=updateState==UpdateState.Current?L.T("güncel"):updateState==UpdateState.Available?L.T("yeni sürüm var"):null;
   versionLink.Text="v"+AppInfo.Version+(state==null?"":" · "+state);
   Color muted=secondary.IsEmpty?SystemColors.GrayText:secondary, accent=dark?AppPalette.Mint:AppPalette.Accent;
   Color color=updateState==UpdateState.Available?accent:muted; versionLink.ForeColor=color;
  }
  readonly Label trayHelp=LabelOf("",9,false);
  // The first check waits a little: right after logon the network is often not up yet.
  DateTime nextUpdateCheck=DateTime.UtcNow.AddSeconds(30);
  bool updateChecking;
  bool startupNoticePending, updateBalloon;
  DateTime startupNoticeAfter, startupNoticeDeadline;
  internal void BeginStartupNotification() { startupNoticePending=true; startupNoticeAfter=DateTime.UtcNow.AddSeconds(8); startupNoticeDeadline=DateTime.UtcNow.AddSeconds(45); }
  internal void TryStartupNotification() {
   if(!startupNoticePending || DateTime.UtcNow<startupNoticeAfter || stateReadPending || notesOpen || !TrayShown) return;
   if((!available || transition || !running) && DateTime.UtcNow<startupNoticeDeadline) return;
   startupNoticePending=false; updateBalloon=false;
   Notify("GoodbyeDPI Tray",status.Text,available?ToolTipIcon.Info:ToolTipIcon.Warning);
  }
  void NotificationClicked() { if(updateBalloon) ShowReleaseNotes(); else Reveal(); }
  // A Windows notification when the system offers one, the tray balloon otherwise.
  void Notify(string title,string body,ToolTipIcon icon) { if(!Toast.Show(title,body,this,NotificationClicked)) tray.ShowBalloonTip(5000,title,body,icon); }

  UpdateState updateState;
  string availableUpdate;
  event Action UpdateStateChanged;


  readonly TableLayoutPanel dashboard=new BufferedLayout();
  readonly TableLayoutPanel footerPanel=new BufferedLayout();

  TableLayoutPanel startupContent,heroRows,siteModeRow;

  readonly ToolTip tips=new ToolTip { InitialDelay=300 };
  readonly SoftPanel heroCard=new SoftPanel();
  bool sizing,stateReadPending; string pendingCommand;
  Form diagnosticsWindow;
  readonly SoftButton themeButton=new SoftButton(), languageButton=new SoftButton();
  // The language picker under the language button, built like the theme picker (see LanguagePicker).
  readonly ToolStripDropDown languageMenu=new ToolStripDropDown { Padding=Padding.Empty,DropShadowEnabled=true,AutoClose=true };
  readonly LanguagePicker languagePicker=new LanguagePicker();
  ToolStripControlHost languageHost;
  void ShowLanguagePicker() {
   if(languageMenu.Visible) { languageMenu.Close(); return; }
   languagePicker.Surface=surface; languagePicker.Ink=foreground; languagePicker.Muted=secondary; languagePicker.Edge=border;
   languagePicker.Accent=AppPalette.Accent; languagePicker.Code=L.Current; languagePicker.Invalidate();
   languageMenu.BackColor=surface; languageMenu.Renderer=new MenuRenderer(surface,foreground,border) { Rounded=true };
   var size=languagePicker.Preferred; languagePicker.Size=size; languageHost.Size=size;
   languageMenu.Show(languageButton,new Point(languageButton.Width-size.Width,languageButton.Height+6));
  }
  // Every text is read once when windows are built, so a new language takes effect by building the main window anew,
  // in this same process: the new window opens where this one is and spreads out of the language button in a growing
  // circle, as a theme change does. This window closes once the new one is on screen.
  internal void ChangeLanguage(string code) {
   if(busy) return;
   if(code==L.Current) return;
   try { L.Save(code); } catch(Exception ex) { ReportError(ex); return; }
   if(commands==null || Program.Ui==null) return;
   var origin=PointToClient(languageButton.PointToScreen(new Point(languageButton.Width/2,languageButton.Height/2)));
   try {
    ThemeReveal.Swap(this,origin,delegate {
     var next=new MainForm(true); next.TakeOver(this);
     Program.Ui.MainForm=next; // closing this window no longer ends the app
     next.Shown+=delegate { quitting=true; BeginInvoke((MethodInvoker)delegate { if(!IsDisposed) Close(); }); };
     next.Show(); next.Activate();
     return next;
    },dark?AppPalette.Mint:AppPalette.Accent);
   } catch(Exception ex) { if(Program.Ui.MainForm!=this && Program.Ui.MainForm!=null) { quitting=true; Close(); } ReportError(ex); }
  }
  // The theme picker under the theme button: the brightness on top, a row of color dots under it (see ThemePicker).
  readonly ToolStripDropDown themeMenu=new ToolStripDropDown { Padding=Padding.Empty,DropShadowEnabled=true,AutoClose=true };
  readonly ThemePicker themePicker=new ThemePicker();
  ToolStripControlHost themeHost;
  string themePreference="dark/blue";
  internal static string BrightnessName(string brightness) { return brightness=="system"?L.T("Otomatik"):brightness=="light"?L.T("Aydınlık"):L.T("Karanlık"); }
  internal static string ColorName(string color) {
   switch(color) { case "cyan": return L.T("Okyanus"); case "rose": return "Sakura"; case "orange": return L.T("Güneş Batımı"); case "green": return L.T("Orman"); case "amber": return L.T("Şampanya"); default: return L.T("Mavi"); }
  }
  // The theme button's name: the color for a colored theme, the brightness for the blue one.
  static string ThemeName(string mode) { string b,c; AppPalette.Split(mode,out b,out c); return c=="blue"?BrightnessName(b):ColorName(c); }
  // A small preview of the theme for the theme button: its background with the accent color; following Windows is half light, half dark.
  internal static void DrawSwatch(Graphics g,RectangleF box,string mode) {
   string b,c; AppPalette.Split(mode,out b,out c); bool lit=b=="light";
   float dot=box.Width*0.36f, cx=box.X+box.Width/2, cy=box.Y+box.Height/2;
   using(var brush=new SolidBrush(AppPalette.BackgroundOf(c,!lit))) g.FillEllipse(brush,box);
   if(b=="system") using(var light=new SolidBrush(AppPalette.BackgroundOf(c,false))) g.FillPie(light,box.X,box.Y,box.Width,box.Height,90,180);
   using(var accent=new SolidBrush(AppPalette.AccentOf(c,!lit))) g.FillEllipse(accent,cx-dot/2,cy-dot/2,dot,dot);
   using(var edge=new Pen(Color.FromArgb(120,128,128,140))) g.DrawEllipse(edge,box);
  }
  // Opens the picker under the theme button (or closes it when it is open), in the theme's current colors.
  void ShowThemePicker() {
   if(themeMenu.Visible) { themeMenu.Close(); return; }
   PaintThemePicker();
   var size=themePicker.Preferred; themePicker.Size=size; themeHost.Size=size;
   themeMenu.Show(themeButton,new Point(themeButton.Width-size.Width,themeButton.Height+6));
  }
  // The picker follows the theme as it changes, so a pick shows in the picker too while it stays open.
  void PaintThemePicker() {
   themePicker.Surface=surface; themePicker.Ink=foreground; themePicker.Muted=secondary; themePicker.Edge=border;
   themePicker.Accent=AppPalette.Accent; themePicker.AccentInk=AppPalette.AccentInk; themePicker.Dark=dark; themePicker.Mode=themePreference;
   themeMenu.BackColor=surface; themeMenu.Renderer=new MenuRenderer(surface,foreground,border) { Rounded=true };
   themePicker.Invalidate();
  }
  const string PreferencesKey=@"Software\GoodbyeDPITray";
  bool quitting,refreshing,busy,running,available,transition,dark;
  int activeProfile=-1;
  readonly bool? themeOverride;
  Color background,surface,foreground,secondary,border;

  public MainForm(bool withTray) : this(withTray,null) {}
  public MainForm(bool withTray,bool? previewDark) {
   themeOverride=previewDark; Text="GoodbyeDPI"; FormBorderStyle=FormBorderStyle.Sizable; ControlBox=true; MinimizeBox=true; MaximizeBox=true; Font=new Font(Fonts.Ui,10); AutoScaleMode=AutoScaleMode.Dpi; DoubleBuffered=true; SetStyle(ControlStyles.ResizeRedraw,true);
   themePreference=AppPalette.SavedTheme();
   ClientSize=new Size(900,Math.Min(760,Screen.PrimaryScreen.WorkingArea.Height-70)); MinimumSize=new Size(760,740); StartPosition=FormStartPosition.CenterScreen; Icon=Program.AppIcon;
   var scroll=dashboardHost; scroll.Dock=DockStyle.Fill; scroll.AutoScroll=false; Controls.Add(scroll);
   var layout=dashboard; layout.Dock=DockStyle.Fill; layout.AutoSize=false; layout.Padding=new Padding(20,10,20,8); layout.ColumnCount=1; layout.RowCount=8;
   // Rows: (unused, the menus moved to the title bar), status card, notice (no height), connection card, settings, access, action buttons, footer.
   foreach(int height in new[]{0,HeroHeight,0,ChoicesHeight,SettingsHeight,72,ActionRowHeight}) layout.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
   layout.RowStyles.Add(new RowStyle(SizeType.Percent,100)); scroll.Controls.Add(layout);
   // Title bar: Windows' caption is folded into the window (see WndProc), so the app draws the icon and name,
   // the language and theme menus and the minimize, maximize and close buttons in one strip. Dragging, double-click,
   // the system menu and resizing from the top edge still go through Windows.
   titleBar.Dock=DockStyle.Top; titleBar.Height=40; titleBar.Font=new Font(Fonts.Semibold,9.5f); Controls.Add(titleBar);
   var header=new HitThroughFlow { Dock=DockStyle.Right,AutoSize=true,FlowDirection=FlowDirection.RightToLeft,WrapContents=false,Margin=Padding.Empty,Padding=Padding.Empty }; titleBar.Controls.Add(header);
   closeButton.Click+=delegate { Close(); }; maximizeButton.HitThrough=true; minimizeButton.Click+=delegate { WindowState=FormWindowState.Minimized; };
   header.Controls.Add(closeButton); header.Controls.Add(maximizeButton); header.Controls.Add(minimizeButton);
   Resize+=delegate { maximizeButton.Restore=WindowState==FormWindowState.Maximized; };
   // A pick applies at once (spreading out of the theme button) and the picker stays open to try another.
   themeHost=new ToolStripControlHost(themePicker) { Margin=Padding.Empty,Padding=Padding.Empty,AutoSize=false };
   themeMenu.Items.Add(themeHost); Motion.FadeMenu(themeMenu);
   themePicker.Picked+=delegate(string mode) { try { SetThemePreference(mode,true); notice.Text=L.T("Tema kaydedildi."); } catch(Exception ex) { ReportError(ex); } };
   themeButton.Size=new Size(112,26); themeButton.Margin=new Padding(0,7,10,7); themeButton.Circle=true; themeButton.AccessibleName=L.T("Görünüm teması"); themeButton.Glyph="swatch"; themeButton.Font=new Font(Fonts.Ui,9);
   themeButton.Click+=delegate { ShowThemePicker(); };
   // Language picker left of the theme menu: the globe, the language's name and a menu of the languages with their flags.
   int current=Array.IndexOf(L.Codes,L.Current);
   languageButton.Size=new Size(98,26); languageButton.Margin=new Padding(0,7,6,7); languageButton.Circle=true; languageButton.AccessibleName=L.T("Dil")+": "+L.Names[current]; languageButton.Glyph="flag"; languageButton.FlagCode=L.Current; languageButton.Font=new Font(Fonts.Ui,9); languageButton.Text=L.Names[current]+"  ▾"; tips.SetToolTip(languageButton,L.T("Dil")+": "+L.Names[current]);
   // A pick closes the picker and the window changes language in place, spreading out of the language button.
   languageHost=new ToolStripControlHost(languagePicker) { Margin=Padding.Empty,Padding=Padding.Empty,AutoSize=false };
   languageMenu.Items.Add(languageHost); Motion.FadeMenu(languageMenu);
   languagePicker.Picked+=delegate(string code) { languageMenu.Close(); ChangeLanguage(code); };
   languageButton.Click+=delegate { ShowLanguagePicker(); };
   FitPill(languageButton); header.Controls.Add(themeButton); header.Controls.Add(languageButton);
   // Status card: the live shield mark and the state on the left, a line with the active profile and DNS under it,
   // and on the right the break menu and the main button.
   var hero=heroCard; hero.Dock=DockStyle.Fill; hero.Margin=new Padding(0,0,0,12); hero.Padding=new Padding(22,12,22,10); layout.Controls.Add(hero,0,1);
   var heroLayout=new BufferedLayout { Dock=DockStyle.Fill,ColumnCount=2,RowCount=2,BackColor=Color.Transparent };
   heroRows=heroLayout; heroLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); heroLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,330)); heroLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,56)); heroLayout.RowStyles.Add(new RowStyle(SizeType.Percent,100)); hero.Controls.Add(heroLayout);
   status.Dock=DockStyle.Fill; status.Font=new Font(Font.FontFamily,16.5f,FontStyle.Bold); status.MarkScale=1.3f; status.TextAlign=ContentAlignment.MiddleLeft; status.Margin=Padding.Empty; heroLayout.Controls.Add(status,0,0);
   detail.Dock=DockStyle.Fill; detail.Tag="muted"; detail.AutoEllipsis=true; detail.Font=new Font(Fonts.Ui,9.5f); detail.Margin=new Padding(70,0,0,0); heroLayout.Controls.Add(detail,0,1);
   var actions=new FlowLayoutPanel { Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false,Margin=Padding.Empty,Padding=new Padding(0,4,0,0),BackColor=Color.Transparent };
   restart.Text=L.T("Yeniden başlat"); restart.Glyph="restart"; restart.Click+=delegate { Execute("restart",0); };
   pauseButton.Text=L.T("Mola ver");
   toggle.Size=new Size(326,50); toggle.Margin=Padding.Empty; toggle.Font=new Font(Fonts.Semibold,11.5f);
   toggle.PrimaryClick+=delegate { Execute(running?"stop":"start",0); }; toggle.BreakClick+=delegate { ShowPauseMenu(); };
   toggle.HoverChanged+=delegate(int part) { tips.SetToolTip(toggle,part==0?toggle.BreakText:part==1?toggle.Text:null); };
   // Anchored only to the right, the table cell centers the buttons on the card's height (no empty band under them).
   actions.Dispose(); toggle.Anchor=AnchorStyles.Right;
   heroLayout.Controls.Add(toggle,1,0); heroLayout.SetRowSpan(toggle,2);
   // The notice row has no height; results show in the status line's tooltip and errors in a message box.
   notice.Dock=DockStyle.Fill; layout.Controls.Add(notice,0,2);
   BuildChoices(layout); BuildSettings(layout);
   BuildAccess(layout); ConfirmTrayOff=AskTrayOff;
   // Two labeled buttons under the cards: the engine console and the problem report.
   // Restart stays in the tray menu and the jump list.
   var actionRow=new BufferedLayout { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0,0,0,ActionRowHeight-40),BackColor=Color.Transparent }; this.actionRow=actionRow;
   for(int i=0;i<2;i++) actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
   actionRow.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   consoleButton.Text=L.T("Konsol"); consoleButton.Glyph="console"; tips.SetToolTip(consoleButton,L.T("Motor konsolu"));
   reportButton.Text=L.T("Sorun bildir"); reportButton.Glyph="bug";
   int slot=0;
   foreach(var button in new[]{consoleButton,reportButton}) { button.Dock=DockStyle.Fill; button.Corner=10; button.Margin=new Padding(slot==0?0:4,0,slot==1?0:4,0); button.Font=new Font(Fonts.Ui,10); button.AccessibleName=button.Text; actionRow.Controls.Add(button,slot++,0); }
   consoleButton.Click+=delegate { ShowDiagnostics(); }; reportButton.Click+=delegate { ShowReport(); };
   layout.Controls.Add(actionRow,0,6);
   // Footer: developer link on the left; the version with its update state and the About link on the right.
   footerPanel.Dock=DockStyle.Bottom; footerPanel.Height=FooterHeight; footerPanel.Padding=new Padding(0,2,0,0); footerPanel.Font=new Font(Fonts.Ui,9.5f);
   // A hairline above the footer sets it apart from the buttons, with room on both sides of it.
   footerPanel.Paint+=delegate(object sender,PaintEventArgs e) { using(var pen=new Pen(border)) e.Graphics.DrawLine(pen,4,0,footerPanel.Width-5,0); }; footerPanel.ColumnCount=4; footerPanel.RowCount=1; footerPanel.Margin=Padding.Empty;
   footerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); footerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); footerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); footerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
   footerPanel.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   var developer=ProjectLinks.Create(L.T("Geliştirici: trfurkan"),AppInfo.DeveloperUrl,AppPalette.Accent,true); developer.Dock=DockStyle.Fill; footerPanel.Controls.Add(developer,0,0);
   versionLink.AutoSize=true; versionLink.Anchor=AnchorStyles.Right; versionLink.Margin=new Padding(0,0,14,0); versionLink.Tag="muted"; footerPanel.Controls.Add(versionLink,1,0); ShowVersion();
   aboutLink.Text=L.T("Hakkında"); aboutLink.AutoSize=true; aboutLink.Anchor=AnchorStyles.Right; aboutLink.Margin=Padding.Empty; aboutLink.LinkBehavior=LinkBehavior.HoverUnderline; aboutLink.LinkClicked+=delegate { ShowAbout(); }; footerPanel.Controls.Add(aboutLink,3,0);
   // The website's blog: short guides on how the app works and its settings.
   blogLink.Text=L.T("Blog"); blogLink.AutoSize=true; blogLink.Anchor=AnchorStyles.Right; blogLink.Margin=new Padding(0,0,14,0); blogLink.LinkBehavior=LinkBehavior.HoverUnderline; blogLink.LinkClicked+=delegate { try { Process.Start(new ProcessStartInfo(BlogUrl) { UseShellExecute=true }); } catch(Exception ex) { ReportError(ex); } }; footerPanel.Controls.Add(blogLink,2,0);
   layout.Controls.Add(footerPanel,0,7);
   if(withTray) {
    commands=new AppCommands();
    reveal=new EventWaitHandle(false,EventResetMode.AutoReset,RevealEvent);
    var menu=new ContextMenuStrip(); menu.Items.Add(L.T("GoodbyeDPI'ı aç"),null,delegate { Reveal(); }); menu.Items.Add(new ToolStripSeparator());
    // A short menu for the everyday actions: one item that starts, stops or resumes, the break, and quitting.
    // Profiles, DNS and settings live in the window, which the first item opens.
    trayToggle=new ToolStripMenuItem(L.T("Başlat"),null,delegate { Execute(running?"stop":"start",0); }); menu.Items.Add(trayToggle);
    trayPause.Text=L.T("Mola ver");
    trayPause.DropDownItems.Add(L.T("5 dakika durdur"),null,delegate { Execute("pause5",0); });
    trayPause.DropDownItems.Add(L.T("15 dakika durdur"),null,delegate { Execute("pause15",0); }); menu.Items.Add(trayPause);
    menu.Items.Add(new ToolStripSeparator());
    menu.Items.Add(L.T("Arayüzden çık"),null,delegate { DispatchCommand("exit"); });
    bool showTray=true; try { showTray=WindowsIntegration.TrayStartupEnabled(); } catch(Exception ex) { AppInfo.Log(ex.ToString()); }
    tray=new NotifyIcon { Icon=Program.AppIcon,Text="GoodbyeDPI",ContextMenuStrip=menu,Visible=showTray }; tray.MouseClick+=delegate(object sender,MouseEventArgs e) { if(e.Button==MouseButtons.Left) Reveal(); }; /* one click opens it, also from the hidden icons */ menu.Opening+=delegate { if(!busy) RefreshState(); }; tray.BalloonTipClicked+=delegate { NotificationClicked(); };
    trayHelp.Text=TrayHelp(showTray);
   }
   if(withTray) Shown+=async delegate { await Task.Delay(4000); if(!IsDisposed && !accessExpanded) PrepareAccessFull(); };
   if(withTray) Shown+=delegate { CheckOtherToolsSoon(); };
   Shown+=delegate { if(withTray) WindowsIntegration.RegisterJumpList(); if(WindowState==FormWindowState.Minimized && TrayShown) { Hide(); ShowInTaskbar=false; } };
   Resize+=delegate { if(WindowState==FormWindowState.Minimized && TrayShown) HideToTray(); };
   FormClosing+=delegate(object sender,FormClosingEventArgs e) { if(busy && e.CloseReason==CloseReason.UserClosing) { e.Cancel=true; return; } if(!quitting && e.CloseReason==CloseReason.UserClosing && TrayShown) { e.Cancel=true; HideToTray(); } };
   SystemEvents.UserPreferenceChanged+=ThemeChanged;
   // Animation pace follows the window: full while it can be seen, off when minimized or in the tray.
   Activated+=delegate { UpdatePace(); }; Deactivate+=delegate { UpdatePace(); }; VisibleChanged+=delegate { UpdatePace(); }; Resize+=delegate { UpdatePace(); };
   timer.Interval=250; timer.Tick+=delegate { if(reveal!=null && reveal.WaitOne(0)) Reveal(); string command=commands==null?null:commands.Poll(); if(command!=null) DispatchCommand(command); TryStartupNotification(); if(++refreshTicks>=(Visible && WindowState!=FormWindowState.Minimized?8:40)) { refreshTicks=0; if(!busy && !sizing) RefreshStateAsync(); if(!sizing && Visible) ApplyTheme(false); if(DateTime.UtcNow>=nextUpdateCheck && !startupNoticePending) CheckForUpdateAsync(); } }; if(withTray) timer.Start();
   SizeChanged+=delegate { if(WindowState!=FormWindowState.Minimized) FitDashboard(); }; ResizeBegin+=delegate { sizing=true; }; ResizeEnd+=delegate { sizing=false; FitDashboard(); };
   // The layout above is written at 100 %; on a scaled screen every size, margin and row grows with the text.
   ApplyScale(DeviceDpi/96f);
   DpiChanged+=delegate(object sender,DpiChangedEventArgs e) { ui=e.DeviceDpiNew/96f; FitPill(languageButton); FitPill(themeButton); FitDashboard(); };
   SetOpeningSize(); ApplyTheme(true); FitDashboard(); if(withTray) { Shown+=delegate { RefreshStateAsync(); }; } else RefreshState();
  }
  static Label LabelOf(string text,float size,bool bold) { return new Label { Text=text,Dock=DockStyle.Fill,Font=new Font(Fonts.Ui,size,bold?FontStyle.Bold:FontStyle.Regular),AutoEllipsis=true }; }
  // A section heading: the title in plain bold, as in the old window.
  static Control SectionTitle(string glyph,string text) {
   var row=new FlowLayoutPanel { Dock=DockStyle.Fill,FlowDirection=FlowDirection.LeftToRight,WrapContents=false,Margin=Padding.Empty,Padding=Padding.Empty };
   row.Controls.Add(new Label { Text=text,Font=new Font(Fonts.Semibold,12f),AutoSize=true,Margin=new Padding(0,1,0,0) });
   return row;
  }
  TableLayoutPanel Section(TableLayoutPanel parent,string glyph,string title,int[] rows,int row=4) {
   var box=new SoftPanel { Dock=DockStyle.Fill,Margin=new Padding(0,0,0,12),Padding=new Padding(22,12,22,8) }; parent.Controls.Add(box,0,row);
   var content=new BufferedLayout { Dock=DockStyle.Fill,ColumnCount=1,RowCount=rows.Length,BackColor=Color.Transparent,Margin=Padding.Empty };
   foreach(int height in rows) content.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
   content.Controls.Add(SectionTitle(glyph,title),0,0); box.Controls.Add(content); return content;
  }
  // A quick check of the blocked sites with the current profile: each site's icon with a small result badge.
  // Google is checked too, without a tag, to tell a blocked site from a missing internet connection.
  static readonly string[] QuickSites={"discord.com","roblox.com","wattpad.com"};
  static readonly Color[] QuickColors={Color.FromArgb(88,101,242),Color.FromArgb(57,59,61),Color.FromArgb(255,80,10)};
  const string ControlSite="google.com";
  readonly AccessChip[] accessChips=new AccessChip[QuickSites.Length];
  readonly SoftButton accessRun=new SoftButton(), quickRun=new SoftButton();
  readonly HintLabel accessSummary=new HintLabel();
  // The summary line stays short ("3/3 açıldı · 13:54"); the profile, DNS and any advice sit in its tooltip.
  string quickSummary="",quickTip="",accessContextKey;
  int accessGeneration;
  AccessContext CaptureAccessContext() { var snapshot=AccessContext.Capture(activeProfile,running); snapshot.Key+="|"+transition; return snapshot; }
  void ShowAccessSummary() {
   string text=accessExpanded?accessFull==null?"":accessFull.Summary:quickSummary;
   string tip=accessExpanded?accessFull==null?"":accessFull.SummaryTip:quickTip;
   accessSummary.Text=String.IsNullOrEmpty(text)?L.T("Sitelerin bu profille açılıp açılmadığını dene."):text;
   tips.SetToolTip(accessSummary,String.IsNullOrEmpty(tip)?text:tip);
   // After a failed quick test the line offers the profile finder: accent color, a dot, and a click opens it.
   bool offer=suggestFinder && !accessExpanded;
   accessSummary.AccentColor=AppPalette.Accent; accessSummary.Accent=offer; accessSummary.Cursor=offer?Cursors.Hand:Cursors.Default;
  }
  // Set when the quick test ran with GoodbyeDPI on and the internet up, yet a site did not open.
  bool suggestFinder;
  // The window shows with GoodbyeDPI already running (e.g. it started with Windows): one quick test runs by itself,
  // so the chips say whether the sites open instead of sitting empty. Once per window; only while it is on screen.
  bool openCheckDone;
  void CheckAccessOnOpen() {
   if(openCheckDone || commands==null || !Visible || WindowState==FormWindowState.Minimized || !running || busy || transition || accessTested || accessTesting) return;
   openCheckDone=true; RecheckAccessSoon();
  }
  void InvalidateAccessResults() {
   // "Settings changed" only means something after a test ran; before that the summary keeps its question.
   accessGeneration++; suggestFinder=false; quickSummary=accessTested?L.T("Ayarlar değişti; yeniden test et."):""; quickTip="";
   foreach(var chip in accessChips) if(chip!=null) { chip.State=AccessChip.Phase.Idle; tips.SetToolTip(chip,L.T("Yeniden test gerekli")); }
   if(accessFull!=null) accessFull.InvalidateResults();
   ShowAccessSummary();
  }
  void CheckAccessContext() {
   string key=CaptureAccessContext().Key;
   if(accessContextKey!=null && accessContextKey!=key) InvalidateAccessResults();
   accessContextKey=key;
  }
  bool accessTesting,accessTested;
  void BuildAccess(TableLayoutPanel layout) {
   // One row: the title, the three site chips, a short summary and the test button. Expanded, the detailed test
   // takes the room under it and the chips step aside.
   var box=new SoftPanel { Dock=DockStyle.Fill,Margin=new Padding(0,0,0,12),Padding=new Padding(22,10,12,10) }; layout.Controls.Add(box,0,5);
   var content=new BufferedLayout { Dock=DockStyle.Fill,ColumnCount=4,RowCount=2,BackColor=Color.Transparent,Margin=Padding.Empty };
   content.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); content.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); content.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
   content.RowStyles.Add(new RowStyle(SizeType.Absolute,40)); content.RowStyles.Add(new RowStyle(SizeType.Percent,100)); box.Controls.Add(content);
   var title=new Label { Text=L.T("Erişim"),Font=new Font(Fonts.Semibold,12f),AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(0,0,14,0) }; content.Controls.Add(title,0,0);
   var chips=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Anchor=AnchorStyles.Left,Margin=Padding.Empty,BackColor=Color.Transparent };
   for(int i=0;i<QuickSites.Length;i++) { accessChips[i]=new AccessChip(QuickSites[i],QuickColors[i]) { Font=new Font(Fonts.Ui,9.5f) }; accessChips[i].Size=accessChips[i].GetPreferredSize(Size.Empty); accessChips[i].Margin=new Padding(0,0,6,0); accessChips[i].Cursor=Cursors.Hand; accessChips[i].Click+=delegate { RunAccessCheck(); }; tips.SetToolTip(accessChips[i],L.T("Henüz denenmedi")); chips.Controls.Add(accessChips[i]); }
   content.Controls.Add(chips,1,0); accessChipRow=chips;
   accessSummary.AutoSize=false; accessSummary.AutoEllipsis=true; accessSummary.Anchor=AnchorStyles.Left|AnchorStyles.Right; accessSummary.Height=40; accessSummary.Wrap=true; accessSummary.TextAlign=ContentAlignment.MiddleLeft; accessSummary.Tag="muted"; accessSummary.Font=new Font(Fonts.Ui,9.5f); accessSummary.Margin=new Padding(8,0,8,0); accessSummary.Text=L.T("Sitelerin bu profille açılıp açılmadığını dene."); content.Controls.Add(accessSummary,2,0);
   accessSummary.Click+=delegate { if(suggestFinder && !accessExpanded && findProfile.Enabled) FindProfile(); };
   var buttons=new FlowLayoutPanel { AutoSize=true,FlowDirection=FlowDirection.RightToLeft,WrapContents=false,Anchor=AnchorStyles.Right,Margin=Padding.Empty,BackColor=Color.Transparent };
   accessRun.Glyph="list"; accessRun.Text=L.T("Detaylı test"); accessRun.Size=new Size(140,40); accessRun.Corner=10; accessRun.Margin=Padding.Empty; accessRun.Click+=delegate { ToggleAccess(); }; tips.SetToolTip(accessRun,AccessProbe.Domains.Length+L.T(" site, tek tek sonuç ve süre")); buttons.Controls.Add(accessRun);
   // A small refresh button runs the quick check of the three sites again; it spins while the check runs.
   quickRun.Glyph="restart"; quickRun.IconOnly=true; quickRun.Text=L.T("Test et"); quickRun.AccessibleName=quickRun.Text; quickRun.Size=new Size(40,40); quickRun.Circle=true; quickRun.Margin=new Padding(0,0,6,0); quickRun.Click+=delegate { RunAccessCheck(); }; tips.SetToolTip(quickRun,L.T("Test et")); buttons.Controls.Add(quickRun);
   content.Controls.Add(buttons,3,0);
   accessHost.Dock=DockStyle.Fill; accessHost.Visible=false; accessHost.Margin=new Padding(0,6,0,0); content.Controls.Add(accessHost,0,1); content.SetColumnSpan(accessHost,4);
   accessCollapse.Glyph="up"; accessCollapse.IconOnly=true; accessCollapse.Text=L.T("Küçült"); accessCollapse.AccessibleName=accessCollapse.Text; accessCollapse.Size=new Size(40,40); accessCollapse.Corner=10; accessCollapse.Margin=new Padding(8,0,0,0); accessCollapse.Visible=false; accessCollapse.Click+=delegate { ToggleAccess(); }; tips.SetToolTip(accessCollapse,accessCollapse.Text); buttons.Controls.Add(accessCollapse); buttons.Controls.SetChildIndex(accessCollapse,0);
  }
  // Expanded, the card holds the full access test (every site, retry buttons and details) in place of the chips;
  // the settings card steps aside to make room and comes back when the card is folded again.
  readonly SoftButton accessCollapse=new SoftButton();
  readonly Panel accessHost=new Panel();
  Control accessChipRow;
  AccessTestForm accessFull;
  bool accessExpanded;
  // Opening slides the settings card shut while the access card grows into its place (and the reverse on closing),
  // over about a quarter second with an ease in and out. With Windows animations off it switches at once.
  float accessOpen, accessFrom, accessTo; int accessStart; bool accessClock;
  readonly System.Windows.Forms.Timer accessAnim=new System.Windows.Forms.Timer { Interval=10 };
  const int AccessDuration=340;
  void ToggleAccess() {
   accessExpanded=!accessExpanded;
   if(accessExpanded) {
    PrepareAccessFull();
    if(accessFull==null) { accessFull=new AccessTestForm(dark,delegate { return running; }); accessFull.Context=CaptureAccessContext; accessFull.SummaryChanged=ShowAccessSummary; accessHost.Controls.Add(accessFull); accessFull.Show(); ApplyTheme(false); }
    accessHost.Visible=true; accessChipRow.Visible=false; accessRun.Visible=false; quickRun.Visible=false; accessCollapse.Visible=true;
   }
   ShowAccessSummary();
   // The clock starts on the first frame: building the detailed test the first time takes a moment and must not eat the motion.
   accessFrom=accessOpen; accessTo=accessExpanded?1:0; accessClock=false;
   if(!Motion.Enabled) { accessOpen=accessTo; FinishAccessMove(); return; }
   // While the cards move only their frames are laid out; the tiles and the site list come back when they stop.
   SetCardContent(false);
   if(accessAnim.Tag==null) { accessAnim.Tag=true; accessAnim.Tick+=delegate { StepAccessMove(); }; }
   accessAnim.Start();
  }
  // Building the detailed test the first time takes a few hundred milliseconds; the real app does it ahead,
  // a few seconds after the window shows, so the first click opens it at once.
  void PrepareAccessFull() {
   if(accessFull!=null || IsDisposed) return;
   accessFull=new AccessTestForm(dark,delegate { return running; }); accessFull.Context=CaptureAccessContext; accessFull.SummaryChanged=ShowAccessSummary; accessHost.Controls.Add(accessFull); accessFull.Show(); ApplyTheme(false);
  }
  void StepAccessMove() {
   // The first pass lays the new content out at the start position (the slow part), then the clock starts.
   if(!accessClock) { FitDashboard(); Update(); accessStart=Motion.Now; accessClock=true; return; }
   float t=Math.Min(1,(Motion.Now-accessStart)/(float)AccessDuration);
   accessOpen=accessFrom+(accessTo-accessFrom)*Motion.EaseInOut(t); FitDashboard(); Update();
   if(t>=1) { accessAnim.Stop(); FinishAccessMove(); }
  }
  void SetCardContent(bool shown) {
   if(startupContent!=null) foreach(Control child in startupContent.Controls) child.Visible=shown;
   if(accessFull!=null) accessFull.Visible=shown;
  }
  void FinishAccessMove() {
   SetCardContent(true);
   // The settings card keeps its place in the layout (a hidden control would shift the rows); its row just gets no height.
   if(!accessExpanded) { accessHost.Visible=false; accessChipRow.Visible=true; accessRun.Visible=true; quickRun.Visible=true; accessCollapse.Visible=false; }
   ShowAccessSummary(); FitDashboard(); if(!accessExpanded) accessRun.Focus();
  }
  void PaintAccessChips() {
   bool contrast=SystemInformation.HighContrast;
   foreach(var chip in accessChips) { if(chip==null) continue;
    chip.BackColor=surface; chip.Fill=contrast?surface:background; chip.Edge=border; chip.Ink=foreground; chip.Muted=secondary;
    chip.Good=contrast?foreground:dark?Color.FromArgb(74,222,128):Color.FromArgb(22,135,74); chip.Bad=contrast?foreground:dark?Color.FromArgb(248,113,113):Color.FromArgb(196,52,62); chip.Spin=contrast?foreground:dark?AppPalette.Mint:AppPalette.Accent; chip.Invalidate(); }  }
  // Opens a real HTTPS connection to each site at once; nothing is sent anywhere else.
  async void RunAccessCheck() {
   if(accessTesting || IsDisposed || busy || transition) return;
   CheckAccessContext(); var context=CaptureAccessContext(); int revision=accessGeneration;
   // The button stays in full color while it spins (a second click is ignored above); a grey disabled button read as broken.
   accessTesting=true; quickRun.Spinning=true; bool completed=false; suggestFinder=false; quickSummary=L.T("Siteler deneniyor…"); quickTip=""; ShowAccessSummary();
   foreach(var chip in accessChips) { chip.State=AccessChip.Phase.Testing; tips.SetToolTip(chip,L.T("Test ediliyor…")); }
   int reached=0;
   try {
    await Task.Run(delegate { AccessProbe.ForgetCachedAnswers(); });
    var control=Task.Run(delegate { return AccessProbe.Run(ControlSite); });
    var jobs=new Task<AccessProbe.Result>[QuickSites.Length];
    for(int i=0;i<QuickSites.Length;i++) { string domain=QuickSites[i]; jobs[i]=Task.Run(delegate { return AccessProbe.Run(domain); }); }
    for(int i=0;i<jobs.Length;i++) {
     var result=await jobs[i]; if(IsDisposed) return;
     CheckAccessContext(); if(revision!=accessGeneration) return;
     var chip=accessChips[i];
     chip.State=result.Reached?AccessChip.Phase.Reached:AccessChip.Phase.Failed;
     tips.SetToolTip(chip,result.Status+(String.IsNullOrEmpty(result.Detail)?"":" · "+result.Detail));
     if(result.Reached) {
      reached++;
      // The first time a site opens, its own icon replaces the letter.
      if(SiteIcons.Load(chip.Domain)==null) { string domain=chip.Domain; var picture=await Task.Run(delegate { return SiteIcons.Fetch(domain); }); if(!IsDisposed) chip.Icon=picture; }
     }
    }
    bool online=(await control).Reached; if(IsDisposed) return;
    CheckAccessContext(); if(revision!=accessGeneration) return;
    string time=DateTime.Now.ToString("HH:mm"), advice=!online && reached==0?L.T(" İnternet bağlantını kontrol et."):!running?L.T(" GoodbyeDPI kapalıyken denendi."):"";
    // A site failed while GoodbyeDPI runs and the internet works: another profile may open it, so the line offers the finder.
    suggestFinder=running && online && reached<QuickSites.Length;
    // The line beside the chips is short: no "Quick test" prefix, and with the offer no time either (both stay in the tooltip).
    quickSummary=suggestFinder?reached+"/"+QuickSites.Length+" "+L.T("açıldı")+" · "+L.T("Profil bul")+" ›":reached+"/"+QuickSites.Length+" "+L.T("açıldı")+" · "+time+(advice.Length>0?" · "+L.T("ayrıntı için üzerine gel"):"");
    quickTip=L.T("Hızlı test")+" · "+time+" · "+reached+"/"+QuickSites.Length+L.T(" site açıldı.")+advice+(suggestFinder?"\n"+L.T("Tıkla: profiller senin hattında sırayla denenir."):"")+"\n"+context.Caption; accessTested=true; ShowAccessSummary(); completed=true;
   } catch(Exception ex) { AppInfo.Log("Hızlı erişim testi: "+ex); if(revision==accessGeneration) { quickSummary=L.T("Test tamamlanamadı."); ShowAccessSummary(); foreach(var chip in accessChips) if(chip.State==AccessChip.Phase.Testing) chip.State=AccessChip.Phase.Idle; } }
   finally { accessTesting=false; if(!IsDisposed) { quickRun.Spinning=false; if(completed) quickRun.Flash(); } }
  }
  // After a change that restarts the engine, check again once it had a moment to come up.
  async void RecheckAccessSoon() { if(commands==null) return; await Task.Delay(2500); if(!IsDisposed && running && !busy) RunAccessCheck(); }
  // A quiet caption above each choice.
  static Control ChoiceTitle(string glyph,string text) {
   var row=new FlowLayoutPanel { Dock=DockStyle.Fill,FlowDirection=FlowDirection.LeftToRight,WrapContents=false,Margin=Padding.Empty,Padding=Padding.Empty };
   row.Controls.Add(new Label { Text=text,Font=new Font(Fonts.Ui,10),AutoSize=true,Tag="muted",Margin=new Padding(0,4,0,0) });
   return row;
  }
  // The connection card under the status: the profile on the left, the DNS server on the right.
  void BuildChoices(TableLayoutPanel layout) {
   var box=new SoftPanel { Dock=DockStyle.Fill,Margin=new Padding(0,0,0,12),Padding=new Padding(22,14,22,8) }; layout.Controls.Add(box,0,3);
   var card=new BufferedLayout { Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=Padding.Empty,BackColor=Color.Transparent };
   card.RowStyles.Add(new RowStyle(SizeType.Absolute,32)); card.RowStyles.Add(new RowStyle(SizeType.Percent,100)); box.Controls.Add(card);
   card.Controls.Add(SectionTitle(null,L.T("Bağlantı ayarları")),0,0);
   var choices=new BufferedLayout { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty,BackColor=Color.Transparent };
   choices.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,55)); choices.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,45)); choices.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   card.Controls.Add(choices,0,1);
   var left=new BufferedLayout { Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Margin=new Padding(0,0,12,0),BackColor=Color.Transparent }; choiceRows=left;
   foreach(int h in new[]{30,48,22,22}) left.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
   var caption=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty,BackColor=Color.Transparent };
   caption.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); caption.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); caption.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   caption.Controls.Add(ChoiceTitle(null,L.T("Profil")),0,0);
   findLink.Text=L.T("Uygun profil bul"); findLink.AutoSize=true; findLink.Anchor=AnchorStyles.Right; findLink.Margin=new Padding(0,5,0,0); findLink.LinkBehavior=LinkBehavior.HoverUnderline; findLink.LinkClicked+=delegate { if(findProfile.Enabled) FindProfile(); }; tips.SetToolTip(findLink,L.T("Profilleri senin hattında sırayla dener."));
   caption.Controls.Add(findLink,1,0); left.Controls.Add(caption,0,0);
   var selection=new BufferedLayout { Dock=DockStyle.Fill,ColumnCount=1,RowCount=1,Margin=Padding.Empty };
   selection.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   foreach(int id in Program.MotorProfiles(0)) profiles.Items.Add(Program.Names[id]);
   profiles.Dock=DockStyle.Top; profiles.Height=40; profiles.Corner=10;
   profiles.Describe=delegate(int position) { var ids=Program.MotorProfiles(0); return position>=0 && position<ids.Length?Program.Describe(ids[position]):null; };
   profiles.SelectedIndexChanged+=delegate { UpdateSelection(); }; selection.Controls.Add(profiles,0,0); profiles.SelectedIndex=0;
   // A profile picked from the menu is applied at once, like the DNS server.
   profiles.Picked+=delegate { ApplyPicked(); };
   // The last entry of the profile menu lets the app find a profile that works on this line.
   findProfile.Text=L.T("Uygun profil bul"); findProfile.Click+=delegate { FindProfile(); };
   profiles.ExtraText=findProfile.Text; profiles.ExtraHint=L.T("Profilleri senin hattında sırayla dener."); profiles.ExtraEnabled=delegate { return findProfile.Enabled; }; profiles.Extra=delegate { if(findProfile.Enabled) FindProfile(); }; left.Controls.Add(selection,0,1);
   hint.Dock=DockStyle.Fill; hint.Font=new Font(Fonts.Ui,9.5f); hint.Tag="muted"; hint.AutoEllipsis=true; left.Controls.Add(hint,0,2);
   pending.Dock=DockStyle.Fill; pending.Tag="muted"; pending.AutoEllipsis=true; left.Controls.Add(pending,0,3); pending.TextChanged+=delegate { FitDashboard(); };
   choices.Controls.Add(left,0,0);
   var right=new BufferedLayout { Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=new Padding(12,0,0,0),BackColor=Color.Transparent };
   foreach(int h in new[]{30,48,22}) right.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
   right.Controls.Add(ChoiceTitle("\uE774",L.T("DNS sunucusu")),0,0);
   dnsServer.Dock=DockStyle.Top; dnsServer.Height=40; dnsServer.Corner=10; dnsServer.Margin=new Padding(0,2,0,2); dnsServer.AccessibleName=L.T("DNS sunucusu");
   foreach(int id in DnsChoice.Order) dnsServer.Items.Add(L.T(DnsChoice.Names[id]));
   dnsServer.SelectedIndex=DnsChoice.Position; right.Controls.Add(dnsServer,0,1);
   dnsHelp.Dock=DockStyle.Fill; dnsHelp.Font=new Font(Fonts.Ui,9.5f); dnsHelp.AutoEllipsis=true; dnsServer.SelectedIndexChanged+=delegate { UpdateSelection(); }; dnsHelp.Tag="muted"; right.Controls.Add(dnsHelp,0,2);
   dnsServer.SelectedIndexChanged+=delegate { if(!refreshing && dnsServer.SelectedIndex>=0) Execute("dns",DnsChoice.Order[dnsServer.SelectedIndex]); };
   choices.Controls.Add(right,1,0);
  }
  Label[] settingsHelp;
  TableLayoutPanel choiceRows;
  readonly Label[] settingsInfo=new Label[4];
  readonly LinkLabel findLink=new LinkLabel();
  // Where GoodbyeDPI works (every site or only the blocked ones), as its own card above Settings. Both share the settings
  // row, so they slide aside together when the detailed access test opens.
  readonly SiteModeCard siteMode=new SiteModeCard();
  readonly SoftButton siteListButton=new SoftButton(), siteHelpButton=new SoftButton();
  internal const string BlogUrl="https://trfurkan.github.io/GoodbyeDPI-Tray/blog/";
  internal const string SitesHelpUrl="https://trfurkan.github.io/GoodbyeDPI-Tray/blog/yalnizca-engelli-siteler.html";
  void BuildSiteMode(TableLayoutPanel stack) {
   // One row, as thick as the access card: the title, "?" and the pill on the left, the site list button on the right.
   var box=new SoftPanel { Dock=DockStyle.Fill,Margin=new Padding(0,0,0,12),Padding=new Padding(22,10,12,10) }; stack.Controls.Add(box,0,0);
   var row=new BufferedLayout { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,BackColor=Color.Transparent,Margin=Padding.Empty,Padding=Padding.Empty };
   row.ColumnCount=3; row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); row.RowStyles.Add(new RowStyle(SizeType.Percent,100)); box.Controls.Add(row);
   siteMode.Dock=DockStyle.Fill; siteMode.Margin=new Padding(0,0,12,0); row.Controls.Add(siteMode,0,0);
   siteListButton.Glyph="link"; siteListButton.Text=L.T("Site listesi"); siteListButton.Size=new Size(140,40); siteListButton.Corner=10; siteListButton.Margin=Padding.Empty; siteListButton.Anchor=AnchorStyles.Right;
   siteListButton.Click+=delegate { ShowSiteList(); }; tips.SetToolTip(siteListButton,L.T("Hangi sitelere karışıldığını gör ve düzenle")); row.Controls.Add(siteListButton,2,0);
   // A round "?" next to it, like the refresh button of the access card, opens a page about the choice.
   siteHelpButton.Glyph="ch:"; siteHelpButton.IconOnly=true; siteHelpButton.Text=L.T("Bu ne işe yarar?"); siteHelpButton.AccessibleName=siteHelpButton.Text; siteHelpButton.Size=new Size(40,40); siteHelpButton.Circle=true; siteHelpButton.Margin=new Padding(0,0,6,0); siteHelpButton.Anchor=AnchorStyles.Right;
   siteHelpButton.Click+=delegate { try { Process.Start(new ProcessStartInfo(SitesHelpUrl) { UseShellExecute=true }); } catch(Exception ex) { ReportError(ex); } }; tips.SetToolTip(siteHelpButton,siteHelpButton.Text); row.Controls.Add(siteHelpButton,1,0);
   // The hidden checkbox keeps the setting and sends it to the service, as before; the card shows and changes it.
   siteMode.Picked+=delegate(bool on) { sitesOnly.Checked=on; };
   sitesOnly.CheckedChanged+=delegate { siteMode.SitesOnly=sitesOnly.Checked; };
   sitesOnly.EnabledChanged+=delegate { siteMode.Enabled=sitesOnly.Enabled; };
  }
  void PaintSiteMode() {
   siteMode.Surface=surface; siteMode.Ink=foreground; siteMode.Muted=secondary; siteMode.Edge=border; siteMode.Accent=AppPalette.Accent;
   siteMode.Invalidate();
  }
  void BuildSettings(TableLayoutPanel layout) {
   // The settings row holds two cards: where GoodbyeDPI works on top, the settings under it.
   var stack=new BufferedLayout { Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=Padding.Empty,Padding=Padding.Empty,BackColor=Color.Transparent };
   stack.RowStyles.Add(new RowStyle(SizeType.Absolute,SiteModeHeight)); stack.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   layout.Controls.Add(stack,0,4); siteModeRow=stack; BuildSiteMode(stack);
   // Standard checkboxes with their explanations underneath.
   var content=Section(stack,"\uE713",L.T("Ayarlar"),new[]{32,0},1); startupContent=content; content.RowStyles[1].SizeType=SizeType.Percent; content.RowStyles[1].Height=100;
   var grid=new BufferedLayout { Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=Padding.Empty,BackColor=Color.Transparent };
   grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   // The first setting needs no explanation, so its row is just the checkbox; the other two share the rest.
   grid.RowStyles.Add(new RowStyle(SizeType.Absolute,34)); for(int i=1;i<3;i++) grid.RowStyles.Add(new RowStyle(SizeType.Percent,50f));
   content.Controls.Add(grid,0,1);
   engineStartup.Text=L.T("Windows açıldığında GoodbyeDPI'ı başlat");
   startup.Text=L.T("Sistem tepsisinde göster");
   quicBlock.Text=L.T("Tarayıcılarda QUIC'i engelle");
   sitesOnly.Text=L.T("Yalnızca engelli sitelere uygula");
   var boxes=new[]{engineStartup,startup,quicBlock};
   var helpLabels=new[]{new Label(),trayHelp,new Label(),new Label()}; settingsHelp=helpLabels;
   trayHelp.Text=TrayHelp(true);
   helpLabels[2].Text=L.T("Discord gibi siteler tarayıcıda açılmıyorsa açık kalsın. Yalnızca GoodbyeDPI çalışırken etkilidir.");
   helpLabels[3].Text=L.T("Varsayılan liste: Discord, Roblox ve Wattpad. Siteler bölümünden düzenleyebilirsin.");
   for(int i=0;i<boxes.Length;i++) {
    var row=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=2,Margin=new Padding(0,0,0,4),BackColor=Color.Transparent };
    row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
    row.RowStyles.Add(new RowStyle(SizeType.Absolute,28)); row.RowStyles.Add(new RowStyle(SizeType.Percent,100));
    var box=boxes[i]; box.Dock=DockStyle.Fill; box.AutoSize=false; box.UseVisualStyleBackColor=false; box.Margin=Padding.Empty;
    row.Controls.Add(box,0,0);
    // 5: when the window is short the explanations go; an info mark next to each setting keeps them one hover away.
    var info=new Label { Text="\uE946",Font=new Font(SoftButton.IconFamily,10),AutoSize=true,Tag="muted",Cursor=Cursors.Help,Visible=false,Margin=new Padding(6,6,8,0),AccessibleRole=AccessibleRole.HelpBalloon,AccessibleName=helpLabels[i].Text };
    Label shown=helpLabels[i]; info.Click+=delegate { tips.Show(shown.Text,info,0,info.Height+2,6000); }; tips.SetToolTip(info,helpLabels[i].Text); settingsInfo[i]=info;
    var side=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Margin=Padding.Empty,BackColor=Color.Transparent,Anchor=AnchorStyles.Right };
    side.Controls.Add(info);
    row.Controls.Add(side,1,0);
    var help=helpLabels[i]; help.Font=new Font(Fonts.Ui,9.5f); help.Tag="muted"; help.Dock=DockStyle.Fill; help.Margin=new Padding(Math.Max(16,(int)Math.Round(box.Font.Height*0.95))+10,0,0,0);
    row.Controls.Add(help,0,1); row.SetColumnSpan(help,2);
    tips.SetToolTip(box,help.Text); grid.Controls.Add(row,0,i);
   }
   trayHelp.TextChanged+=delegate { tips.SetToolTip(startup,trayHelp.Text); if(settingsInfo[1]!=null) { tips.SetToolTip(settingsInfo[1],trayHelp.Text); settingsInfo[1].AccessibleName=trayHelp.Text; } };
   quicBlock.CheckedChanged+=delegate { if(!refreshing) Execute(quicBlock.Checked?"quic-on":"quic-off",0); };
   sitesOnly.CheckedChanged+=delegate { if(!refreshing) Execute(sitesOnly.Checked?"sites-on":"sites-off",0); };   // Starting with Windows covers both parts: the service and the tray entry in Task Manager follow this box together.
   // Execute changes the tray entry only after the service change worked, so the two never drift apart.
   engineStartup.CheckedChanged+=delegate {
    if(refreshing) return;
    Execute(engineStartup.Checked?"auto-on":"auto-off",0);
   };
   startup.CheckedChanged+=delegate {
    if(refreshing) return;
    // GoodbyeDPI starting with Windows but no icon means nothing on screen tells the user it runs; ask first.
    if(!startup.Checked && engineStartup.Checked && !ConfirmTrayOff()) { refreshing=true; startup.Checked=true; refreshing=false; return; }
    try {
     if(startup.Checked) Program.RequireOwned();
     WindowsIntegration.SetTrayStartup(startup.Checked);
     notice.Text=startup.Checked?L.T("Tepsi simgesi açıldı, oturum açınca da gelecek."):L.T("Tepsi simgesi gizlendi.");
    } catch(Exception ex) { ReportError(ex); } RefreshState();
   };
  }
  // Replaceable so tests can answer without a dialog.
  internal Func<bool> ConfirmTrayOff;
  bool AskTrayOff() { return AppMessage.Show(this,L.T("GoodbyeDPI bilgisayar açılınca arka planda çalışmaya devam edecek, ama simge olmadan çalıştığını göremezsin. Durumunu görmek için uygulamayı Başlat menüsünden açman gerekir.\n\nSimge yine de gizlensin mi?"),L.T("Simgeyi gizle"),MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes; }
  void Uninstall() {
   if(busy) return;
   try { Process.Start(new ProcessStartInfo(Path.Combine(Program.InstallDir,"GoodbyeDPI.Tray.exe"),"--uninstall") { UseShellExecute=true }); }
   catch(Exception ex) { ReportError(ex); }
  }
  void UpdatePace() {
   // A window replaced on a language change closes after its successor shows; it no longer sets the pace.
   if(Program.Ui!=null && Program.Ui.MainForm!=this) return;
   bool away=!Visible || WindowState==FormWindowState.Minimized;
   // A visible window animates at full rate even when another window has the focus; only hiding it stops the loops.
   Motion.SetPace(away?Motion.Stopped:Motion.Front);
   if(away) TrimSoon(); else trimmed=false;
  }
  // Out of sight the app hands its unused memory back to Windows (Task Manager then shows a few MB instead of tens).
  // It waits a moment first, so a quick minimize and restore does not pay for it.
  [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr process,IntPtr minimum,IntPtr maximum);
  bool trimmed;
  async void TrimSoon() {
   if(trimmed || commands==null) return; trimmed=true;
   await Task.Delay(3000);
   if(IsDisposed || (Visible && WindowState!=FormWindowState.Minimized)) { trimmed=false; return; }
   try { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle,new IntPtr(-1),new IntPtr(-1)); } catch(Exception ex) { AppInfo.Log("Bellek: "+ex.Message); }
  }
  bool TrayShown { get { return tray!=null && tray.Visible; } }
  // The tray setting also decides whether the icon shows now. Without it the window acts like a normal app: minimize goes to the taskbar, closing quits.
  static string TrayHelp(bool shown) { return shown?L.T("Simge saatin yanında durur, oturum açınca da kendiliğinden gelir. Pencereyi kapatınca simgeye küçülür."):L.T("Simge gizli. Pencereyi kapatınca uygulama kapanır; GoodbyeDPI çalışıyorsa çalışmaya devam eder."); }
  void SetTrayVisible(bool show) {
   if(tray==null) return;
   trayHelp.Text=TrayHelp(show);
   if(tray.Visible==show) return;
   tray.Visible=show;
   if(!show && !Visible) Reveal();
  }
  bool revealing;
  void HideToTray() {
   if(!TrayShown || revealing) return;
   Hide(); ShowInTaskbar=false;
  }
  // A manual check (from About) runs even when automatic checks are turned off.
  async void CheckForUpdateAsync(bool manual=false,bool openNotes=false) {
   if(updateChecking || IsDisposed) return;
   if(!manual && !UpdateCheck.Enabled) { nextUpdateCheck=DateTime.UtcNow.AddHours(1); return; }
   updateChecking=true; SetUpdateState(UpdateState.Checking);
   try {
    string latest=await Task.Run(delegate { return UpdateCheck.Fetch(); });
    nextUpdateCheck=DateTime.UtcNow.AddDays(1);
    if(IsDisposed) return;
    if(latest!=null) { ShowUpdate(latest); if(openNotes) ShowReleaseNotes(); } else SetUpdateState(UpdateState.Current);
   } catch(Exception ex) { nextUpdateCheck=DateTime.UtcNow.AddHours(1); AppInfo.Log("Güncelleme denetimi: "+ex.Message); if(!IsDisposed) SetUpdateState(UpdateState.Failed); }
   finally { updateChecking=false; }
  }
  void SetUpdateState(UpdateState state) { updateState=state; if(state==UpdateState.Current) availableUpdate=null; ShowVersion(); var changed=UpdateStateChanged; if(changed!=null) changed(); }
  internal void ShowUpdate(string version) {
   availableUpdate=version; SetUpdateState(UpdateState.Available);
   // Each release is announced once, and only when there is a tray icon to show it.
   if(TrayShown && UpdateCheck.NotifiedVersion!=version) {
    updateBalloon=true;
    Notify("GoodbyeDPI Tray "+version+L.T(" çıktı"),L.T("Hakkında")+" → "+L.T("Neler değişti?"),ToolTipIcon.Info);
    try { UpdateCheck.NotifiedVersion=version; } catch(Exception ex) { AppInfo.Log(ex.ToString()); }
   }
  }
  void ShowReleaseNotes() {
   ShowReleaseNotes(availableUpdate ?? AppInfo.Version,false);
  }
  internal void ShowStartupReleaseNotes() {
   if(UpdateCheck.ShouldShowInstalledNotes(UpdateCheck.SeenNotesVersion,AppInfo.Version)) ShowReleaseNotes(AppInfo.Version,true);
  }
  bool notesOpen;
  void ShowReleaseNotes(string version,bool remember) {
   if(notesOpen) return;
   if(!Visible || WindowState==FormWindowState.Minimized) Reveal();
   using(var dialog=new ReleaseNotesForm(dark,version,version==AppInfo.Version?UpdateCheck.InstalledNotes():UpdateCheck.NotesVersion==version?UpdateCheck.ReleaseNotes:null)) {
    if(remember) dialog.Shown+=delegate { try { UpdateCheck.SeenNotesVersion=version; } catch(Exception ex) { AppInfo.Log("Sürüm notları tercihi: "+ex.Message); } };
    notesOpen=true; try { if(dialog.ShowDialog(Form.ActiveForm ?? this)==DialogResult.OK) DownloadUpdate(); } finally { notesOpen=false; }
   }
  }
  void DownloadUpdate() {
   try {
    var asset=UpdateCheck.DownloadAsset;
    if(asset==null) { Process.Start(new ProcessStartInfo(UpdateCheck.ReleaseUrl) { UseShellExecute=true }); notice.Text=L.T("Sürüm sayfası açıldı, kurucuyu oradan indirebilirsin."); return; }
    using(var dialog=new UpdateDownloadForm(dark,asset)) if(dialog.ShowDialog(Form.ActiveForm ?? this)==DialogResult.OK) notice.Text=L.T("Kurucu açıldı. Güncellemeyi kurulum penceresinden tamamlayabilirsin.");
   }
   catch(Exception ex) { ReportError(ex); }
  }
  void Reveal() {
   // Coming back from the tray, the window is drawn while cloaked and appears complete.
   // Turning the taskbar button on recreates the window, so it happens first, while hidden, and the new window is cloaked.
   // A window started in the tray (--tray) is minimized and hidden. It is restored to normal first: turning the taskbar
   // button on recreates the window, and a minimized new window would send itself back to the tray from the Resize
   // handler, again and again, until the stack ran out.
   bool hidden=!Visible; revealing=true;
   try {
    if(hidden) { if(WindowState==FormWindowState.Minimized) WindowState=FormWindowState.Normal; if(!ShowInTaskbar) ShowInTaskbar=true; Cloak(true); }
    Show(); if(!ShowInTaskbar) ShowInTaskbar=true; WindowState=FormWindowState.Normal;
    BringOnScreen();
    // Coming back from the tray, the drawn window eases in rather than popping up.
    if(hidden) { if(Motion.Enabled) Opacity=0.01; PaintNow(); Cloak(false); Motion.Fade(this); }
   } finally { revealing=false; }
   Activate();
  }
  // A window that was never shown normally (started minimized with --tray) keeps Windows' parking spot for minimized
  // windows (-32000,-32000) and the minimum size after it is restored, so it opened off every screen. Such a window
  // gets its opening size back and is centered on the primary screen; one the user placed on a screen stays put.
  void BringOnScreen() {
   foreach(var screen in Screen.AllScreens) if(screen.WorkingArea.IntersectsWith(Bounds)) return;
   SetOpeningSize(); var area=Screen.PrimaryScreen.WorkingArea;
   Location=new Point(area.X+Math.Max(0,(area.Width-Width)/2),area.Y+Math.Max(0,(area.Height-Height)/2));
  }
  internal void DispatchCommand(string command) {
   if(command=="show") Reveal();
   else if(command=="profiles") { Reveal(); profiles.Focus(); }
   else if(command=="settings") { Reveal(); engineStartup.Focus(); }
   else if(command=="exit") { if(busy) { notice.Text=L.T("İşlem sürüyor; tamamlandıktan sonra çıkabilirsin."); return; } quitting=true; Close(); }
   else if(command=="start" || command=="stop" || command=="restart") {
    // The first read of the service is still under way (the command itself may have opened the app): it goes on after that.
    if(!available && (stateReadPending || status.Text.Length==0)) { pendingCommand=command; return; }
    if(!available) { Reveal(); notice.Text=L.T("Önce kurulumu tamamla."); } else if(!busy && !transition) Execute(command,0); }
  }
  internal void SetServiceState(int profile,ServiceControllerStatus state) {
   int previous=activeProfile; activeProfile=profile; available=profile>=0;
   running=available && state==ServiceControllerStatus.Running;
   DateTime? resumeAt=running?EngineConsole.PauseUntil():null; bool paused=resumeAt.HasValue;
   if(paused) running=false;
   transition=available && state!=ServiceControllerStatus.Running && state!=ServiceControllerStatus.Stopped;
   CheckAccessContext();
   if(available && (previous<0 || SelectedProfile==previous)) SelectProfile(profile);
   status.Text=!available?L.T("Kurulum gerekiyor"):running?L.T("GoodbyeDPI çalışıyor"):transition?L.T("Durum değişiyor…"):L.T("GoodbyeDPI durduruldu");
   detail.Text=available?ProfileLine(profile):L.T("GoodbyeDPI-Installer.exe'yi açıp kurman gerekiyor.");
   if(paused) { status.Text=L.T("Geçici olarak durduruldu"); detail.Text=L.T("Moladan dönüş: ")+resumeAt.Value.ToLocalTime().ToString("HH:mm:ss"); }
   toggle.Text=busy?L.T("Bir saniye…"):paused?L.T("Devam et"):running?L.T("Durdur"):L.T("Başlat");
   toggle.Enabled=available && !busy && !transition;
   restart.Enabled=available && running && !busy && !transition;
   profiles.Enabled=available && !busy && !transition;
   status.State=!available?StatusLabel.Mark.Stopped:busy || transition?StatusLabel.Mark.Busy:running?StatusLabel.Mark.Running:paused?StatusLabel.Mark.Paused:StatusLabel.Mark.Stopped;
   toggle.Busy=busy || transition;
   findProfile.Enabled=available && !busy && !transition && !paused; findLink.Enabled=findProfile.Enabled;
   pauseButton.Enabled=available && (running || paused) && !busy && !transition;
   pauseButton.Text=paused?L.T("Molayı yönet"):L.T("Mola ver"); toggle.BreakText=pauseButton.Text; toggle.BreakEnabled=pauseButton.Enabled;
   toggle.State=paused?SessionPill.Mode.Paused:running?SessionPill.Mode.Running:SessionPill.Mode.Stopped;
   trayPause.Enabled=available && running && !busy && !transition;
   engineStartup.Text=L.T("Windows açıldığında GoodbyeDPI'ı başlat").Replace("GoodbyeDPI",Program.MotorName(activeProfile));
   engineStartup.Enabled=available && !busy && !transition; quicBlock.Enabled=available && !busy && !transition; sitesOnly.Enabled=quicBlock.Enabled; startup.Enabled=!busy;
   UpdateSelection();
   PaintActionGroup();
   if(tray!=null) {
    tray.Text=available?(running?L.T("GoodbyeDPI • Çalışıyor"):L.T("GoodbyeDPI • Durduruldu")):L.T("GoodbyeDPI • Kurulum gerekiyor");
    if(available) tray.Text=tray.Text.Replace("GoodbyeDPI",Program.MotorName(activeProfile));
    trayToggle.Text=paused?L.T("Devam et"):running?L.T("Durdur"):L.T("Başlat"); trayToggle.Enabled=available && !busy && !transition;
   }
  }
  // Only the real app (with its tray icon) changes the service; previews and tests never do.
  void ApplyPicked() { int id=SelectedProfile; if(commands!=null && available && !busy && !transition && id>=0 && id!=activeProfile) Execute("profile",id); }
  // The line under the status: the active profile and, when that profile uses it, the DNS server.
  string ProfileLine(int profile) {
   if(profile<0 || profile>=Program.Names.Length) return "";
   string line=L.T("Etkin profil: ")+Program.Names[profile];
   int dns=DnsChoice.Position;
   if(DnsChoice.Uses(profile) && dns>=0 && dns<dnsServer.Items.Count) line+="  ·  DNS: "+dnsServer.Items[dns];
   return line;
  }
  void UpdateSelection() {
   // A profile that leaves DNS alone does not use the chosen server: the picker goes quiet and says why.
   bool usesDns=DnsChoice.Uses(SelectedProfile);
   dnsServer.Enabled=available && !busy && !transition && usesDns;
   // Under each picker, one short line on what the choice does; it fades in anew whenever the choice changes.
   int i=SelectedProfile;
   int dns=dnsServer.SelectedIndex>=0 && dnsServer.SelectedIndex<DnsChoice.Order.Length?DnsChoice.Order[dnsServer.SelectedIndex]:DnsChoice.Selected;
   dnsHelp.Accent=false; dnsHelp.Text=i<0?"":usesDns?DnsHint(dns):L.T("Bu profil DNS kullanmıyor.");
   bool dirty=available && i!=activeProfile;
   pending.Text=dirty?L.T("Seçtiğin profil henüz uygulanmadı."):available?"":L.T("Kurulumdan sonra profil seçebilirsin.");
   // A choice that is not applied yet takes the line, in the accent color with a dot, until it is.
   hint.AccentColor=AppPalette.Accent; hint.Accent=dirty; hint.Text=pending.Text.Length>0?pending.Text:ProfileHint(i);
  }
  static string ProfileHint(int profile) {
   if(profile<0) return "";
   if(profile>=Program.ProfileCount) return "";
   // What the profile's name means; what it does is in the menu's hover text.
   return profile==0?L.T("Latince \"kale\" demek."):profile==1 || profile==3?L.T("Yunan mitolojisinde gece tanrıçası."):profile==2 || profile==4?L.T("Japon efsanelerindeki dokuz kuyruklu tilki."):L.T("Japon mitolojisinde gök gürültüsü tanrısı.");
  }
  static string DnsHint(int dns) {
   switch(dns) {
    case 0: return L.T("Hızlı · Roblox görselleri açılmayabilir");
    case 1: return L.T("Reklamları ve izleyicileri engeller");
    case 3: return L.T("Zararlı siteleri engeller");
    case 4: return L.T("Kimlik avı sitelerine karşı korur");
    case 5: return L.T("Zararlı ve kimlik avı sitelerini engeller");
    default: return L.T("Filtresiz · önerilen");
   }
  }
  async void Execute(string action,int profile) {
   if(busy) return;
   if(action=="profile" || action=="dns" || action=="start" || action=="stop" || action=="restart" || action.StartsWith("pause") || action.StartsWith("sites") || action.StartsWith("quic")) InvalidateAccessResults();
   stateRevision++; busy=true; notice.Text=L.T("Bir saniye…"); SetServiceState(activeProfile,running?ServiceControllerStatus.Running:ServiceControllerStatus.Stopped);
   string done=action.StartsWith("pause")?L.T("GoodbyeDPI molada. Süre bitince geri gelecek."):action=="profile"?L.T("Profil uygulandı."):action=="stop"?L.T("GoodbyeDPI durduruldu."):action=="auto-on"||action=="auto-off"?L.T("Başlangıç tercihin kaydedildi."):action.StartsWith("quic")?L.T("Tarayıcı ayarın kaydedildi."):action=="dns"?L.T("DNS sunucusu değişti."):action.StartsWith("sites")?L.T("Site ayarın kaydedildi."):L.T("GoodbyeDPI başlatıldı.");
   done=done.Replace("GoodbyeDPI",Program.MotorName(action=="profile"?profile:activeProfile));
   try {
    Program.RequireOwned();
    // Starting next to another tool's engine would only fail in the service; say which tool it is and how to close it.
    if(action=="start" || action=="restart" || (action=="profile" && running)) {
     var other=await Task.Run(delegate { return OtherTools.Running(); });
     if(other!=null) { notice.Text=OtherTools.Short(other); OtherTools.Show(this,other); return; }
    }
    bool applied=await Task.Run(delegate { return UserServiceControl.TryRun(action,profile); });
    if(applied) { notice.Text=done; if(action=="profile") profiles.Flash(); else if(action=="dns") dnsServer.Flash(); if(action=="profile" || action=="dns" || action=="start" || action=="restart" || action.StartsWith("sites")) RecheckAccessSoon(); }
    else {
     // Installs from before 1.5.4 do not let users control the service yet; the next update fixes that.
     notice.Text=L.T("Windows izin isteyebilir, bekle…");
     using(var process=Process.Start(new ProcessStartInfo(Path.Combine(Program.InstallDir,"GoodbyeDPI.Tray.exe"),"--admin "+action+" "+profile) { UseShellExecute=true,Verb="runas",WorkingDirectory=Program.InstallDir })) {
      await Task.Run(delegate { process.WaitForExit(); });
      applied=process.ExitCode==0; notice.Text=applied?done:L.T("Olmadı. Hata penceresinde nedenini görebilirsin.");
     }
    }
    if(applied && (action=="auto-on" || action=="auto-off")) WindowsIntegration.SetTrayStartup(action=="auto-on");
   } catch(System.ComponentModel.Win32Exception ex) { if(ex.NativeErrorCode==1223) notice.Text=L.T("İzin verilmedi, hiçbir şey değişmedi."); else ReportError(ex); }
   catch(Exception ex) { ReportError(ex); }
   finally { busy=false; if(!IsDisposed) RefreshState(); }
  }
  // Once per launch: another DPI tool that runs or starts with Windows is named in the notice line, and in a
  // message too when the window is on screen (not when Windows starts the app quietly in the tray).
  async void CheckOtherToolsSoon() {
   await Task.Delay(2500); if(IsDisposed) return;
   OtherTools.Conflict other;
   try { other=await Task.Run(delegate { return OtherTools.Running() ?? OtherTools.Installed(); }); } catch(Exception ex) { AppInfo.Log("Diğer araçlar: "+ex.Message); return; }
   if(other==null || IsDisposed) return;
   AppInfo.Log("Diğer DPI aracı: "+other.Name+(other.Service==null?"":" ("+other.Service+")"));
   notice.Text=OtherTools.Short(other);
   if(Visible && WindowState!=FormWindowState.Minimized && !busy) OtherTools.Show(this,other);
  }
  void ReportError(Exception ex) { AppInfo.Log(ex.ToString()); notice.Text=L.T("İşlem tamamlanamadı: ")+ex.Message; AppMessage.Show(this,ex.Message,L.T("İşlem tamamlanamadı"),MessageBoxButtons.OK,MessageBoxIcon.Warning); }
  void ShowSiteList() {
   if(busy) return;
   using(var dialog=new SiteListForm(dark)) {
    // Previews and tests open the window too; only the real app sends changes to the service.
    if(commands==null) dialog.Edit=delegate(bool adding,string host) { throw new InvalidOperationException(L.T("Önizlemede site listesi değiştirilemez.")); };
    if(commands==null) dialog.Group=delegate(string id,bool on) { throw new InvalidOperationException(L.T("Önizlemede site listesi değiştirilemez.")); };
    dialog.ShowDialog(this);
   }
   RefreshState(); PaintSiteMode();
  }
  void ShowReport() { using(var dialog=new ReportForm(dark)) dialog.ShowDialog(this); }
  void ShowAbout() { using(var dialog=CreateAboutDialog()) dialog.ShowDialog(this); }
  internal Form CreateAboutDialog() {
   // Laid out like the main window: a header with the logo, then rounded cards. The cards are painted by the dialog
   // itself so every control stays a direct child of it.
   var dialog=new Form { Text=L.T("GoodbyeDPI — Hakkında"),ClientSize=new Size(540,470),Font=Font,AutoScaleMode=AutoScaleMode.Dpi,BackColor=background,ForeColor=foreground,Icon=Program.AppIcon,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false };
   bool plain=SystemInformation.HighContrast; Color card=plain?background:surface;
   var cards=new[]{new Rectangle(20,98,500,196),new Rectangle(20,306,500,92)};
   dialog.Paint+=delegate(object sender,PaintEventArgs e) {
    e.Graphics.SmoothingMode=SmoothingMode.AntiAlias; e.Graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
    float f=Math.Max(1f,dialog.DeviceDpi/96f); int logo=(int)Math.Round(48*f); var logoImage=Program.Logo(logo); e.Graphics.ScaleTransform(f,f);
    e.Graphics.DrawImage(logoImage,24,24,48,48);
    foreach(var r in cards) using(var path=SoftButton.Round(r,24)) using(var brush=new SolidBrush(card)) using(var pen=new Pen(border)) { e.Graphics.FillPath(brush,path); e.Graphics.DrawPath(pen,path); }
    using(var pen=new Pen(border)) e.Graphics.DrawLine(pen,46,192,494,192);
   };
   var heading=new Label { Text="GoodbyeDPI Tray",Font=Fonts.Get(Fonts.Ui,17,FontStyle.Bold),Location=new Point(84,22),Size=new Size(430,32),UseMnemonic=false }; dialog.Controls.Add(heading);
   dialog.Controls.Add(new Label { Text=L.T("Sürüm ")+AppInfo.Version+L.T("  ·  Geliştirici: Furkan"),Location=new Point(86,54),Size=new Size(428,24),ForeColor=secondary });
   dialog.Controls.Add(new Label { Text=AppInfo.Purpose,Location=new Point(42,116),Size=new Size(456,66),BackColor=card });
   Color linkColor=SystemInformation.HighContrast?SystemColors.HotTrack:dark?AppPalette.Mint:AppPalette.Accent;
   var developer=ProjectLinks.Create(L.T("Geliştirici · Furkan / trfurkan"),AppInfo.DeveloperUrl,linkColor); developer.SetBounds(40,200,240,30); developer.BackColor=card; dialog.Controls.Add(developer);
   var licenses=new LinkLabel { Text=L.T("Lisanslar"),Location=new Point(290,200),Size=new Size(90,30),TextAlign=ContentAlignment.MiddleLeft,BackColor=card,LinkBehavior=LinkBehavior.HoverUnderline,LinkColor=linkColor,ActiveLinkColor=linkColor,VisitedLinkColor=linkColor };
   licenses.LinkClicked+=delegate { using(var window=new LicenseForm(Path.Combine(Program.InstallDir,"licenses"),dark,background,surface,foreground,secondary,border)) window.ShowDialog(dialog); };
   dialog.Controls.Add(licenses);
   var notesLink=new LinkLabel { Text=L.T("Neler değişti?"),Location=new Point(384,200),Size=new Size(120,30),TextAlign=ContentAlignment.MiddleLeft,BackColor=card,LinkBehavior=LinkBehavior.HoverUnderline,LinkColor=linkColor,ActiveLinkColor=linkColor,VisitedLinkColor=linkColor };
   notesLink.LinkClicked+=delegate { ShowReleaseNotes(); }; dialog.Controls.Add(notesLink);
   dialog.Controls.Add(new Label { Text=L.T("Motor: GoodbyeDPI-Turkey 0.2.3rc3"),Location=new Point(42,240),Size=new Size(456,40),ForeColor=secondary,BackColor=card });
   var statusIcon=new UpdateStatusIcon { Location=new Point(40,322),Size=new Size(22,22),BackColor=card };
   var statusText=new Label { Location=new Point(70,318),Size=new Size(270,30),TextAlign=ContentAlignment.MiddleLeft,BackColor=card };
   var checkNow=new LinkLabel { Location=new Point(340,318),Size=new Size(160,30),TextAlign=ContentAlignment.MiddleRight,BackColor=card,LinkBehavior=LinkBehavior.HoverUnderline,LinkColor=linkColor,ActiveLinkColor=linkColor,VisitedLinkColor=linkColor,DisabledLinkColor=secondary };
   checkNow.LinkClicked+=delegate { if(updateState==UpdateState.Available) DownloadUpdate(); else CheckForUpdateAsync(true,true); };
   Action showState=delegate {
    if(dialog.IsDisposed) return;
    notesLink.Visible=true;
    statusIcon.State=updateState;
    statusText.Text=updateState==UpdateState.Current?L.T("Güncel sürümü kullanıyorsun."):updateState==UpdateState.Available?L.T("Yeni sürüm var: ")+availableUpdate:updateState==UpdateState.Checking?L.T("Kontrol ediliyor…"):updateState==UpdateState.Failed?L.T("Kontrol edilemedi, internetini kontrol et."):L.T("Güncellemeler henüz kontrol edilmedi.");
    checkNow.Text=updateState==UpdateState.Available?L.T("Yeni sürümü indir"):updateState==UpdateState.Failed?L.T("Tekrar dene"):L.T("Şimdi kontrol et");
    checkNow.Enabled=updateState!=UpdateState.Checking;
   };
   showState(); UpdateStateChanged+=showState; dialog.Disposed+=delegate { UpdateStateChanged-=showState; };
   dialog.Controls.Add(statusIcon); dialog.Controls.Add(statusText); dialog.Controls.Add(checkNow);
   var updates=new ThemeCheckBox { Text=L.T("Yeni sürüm çıkınca haber ver"),Location=new Point(40,354),Size=new Size(460,30),Checked=UpdateCheck.Enabled,BackColor=card,Accent=AppPalette.Accent,Tick=AppPalette.AccentInk,Edge=border,Muted=secondary };
   updates.CheckedChanged+=delegate { try { UpdateCheck.Enabled=updates.Checked; if(updates.Checked) nextUpdateCheck=DateTime.UtcNow; } catch(Exception ex) { ReportError(ex); } };
   dialog.Controls.Add(updates);
   var removeApp=new LinkLabel { Text=L.T("Uygulamayı kaldır"),Location=new Point(26,420),Size=new Size(488,28),TextAlign=ContentAlignment.MiddleLeft,LinkBehavior=LinkBehavior.HoverUnderline }; removeApp.LinkColor=removeApp.ActiveLinkColor=removeApp.VisitedLinkColor=SystemInformation.HighContrast?SystemColors.HotTrack:dark?Color.FromArgb(255,128,128):AppPalette.Danger;
   removeApp.LinkClicked+=delegate { dialog.Close(); Uninstall(); }; dialog.Controls.Add(removeApp);
   // Opening About in the running app checks right away if nothing is known yet.
   if(commands!=null && updateState==UpdateState.Unknown) dialog.Shown+=delegate { CheckForUpdateAsync(true); };
   dialog.HandleCreated+=delegate { WindowsIntegration.ThemeCaption(dialog,dark,background,foreground); }; DialogKit.FitScreen(dialog); Motion.FadeIn(dialog); return dialog;
  }
  // The small pills in the title bar take the width of their label, the icon and the padding around them.
  static void FitPill(SoftButton pill) { pill.Width=TextRenderer.MeasureText(pill.Text,pill.Font).Width+(pill.IconOnly?0:(int)Math.Round(48*pill.DeviceDpi/96f)); }
  // The screen scale (1 at 100 %, 1.5 at 150 %). Sizes in this file are written at 100 % and go through S().
  float ui=1f;
  int S(int pixels) { return (int)Math.Round(pixels*ui); }
  internal void ApplyScale(float factor) { if(factor<=0 || Math.Abs(factor-ui)<0.01f) return; float step=factor/ui; ui=factor; Scale(new SizeF(step,step)); }
  // The console and report buttons are 46 px; the rest of their row is the gap before the footer.
  const int ActionRowHeight=52, SiteModeHeight=72, SettingsHeight=198+SiteModeHeight, ChoicesHeight=168, FooterHeight=34, HeroHeight=116;
  // The height the full layout needs, title bar included: the window opens at this size when the screen allows.
  // Each part is rounded the same way FitDashboard rounds it, or the window ends up a pixel short of the full layout.
  // The footer counts at its fixed height: its current height follows the space left, so it cannot size the window.
  int NaturalHeight() { return titleBar.Height+dashboard.Padding.Vertical+S(FooterHeight)+S(ChoicesHeight)+S(72)+S(ActionRowHeight)+S(HeroHeight+SettingsHeight); }
  // The window gets its final size before it exists, so nothing is resized (and briefly left unpainted) after it
  // shows. With the caption folded into the window, only the side and bottom frames lie outside the client area.
  void SetOpeningSize() {
   int side=GetSystemMetrics(32)+GetSystemMetrics(92), bottom=GetSystemMetrics(33)+GetSystemMetrics(92); // SM_CXFRAME, SM_CYFRAME, SM_CXPADDEDBORDER
   var area=Screen.PrimaryScreen.WorkingArea;
   Size=new Size(S(900)+side*2,Math.Max(MinimumSize.Height,Math.Min(NaturalHeight()+bottom,area.Height-24)));
  }
  // Windows shows a new window as soon as it exists; until the first paint has reached every card it would show
  // black. The window stays cloaked (present but not drawn) until then, and the same when it comes back from the tray.
  [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
  [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr window,IntPtr rect,IntPtr region,int flags);
  bool cloaked,cloakedOnce;
  void Cloak(bool hidden) { if(!IsHandleCreated) return; try { int value=hidden?1:0; DwmSetWindowAttribute(Handle,13,ref value,4); cloaked=hidden; } catch(DllNotFoundException) { } } // DWMWA_CLOAK
  // A safety net: a window that comes to the front while still cloaked is drawn and shown at once.
  protected override void OnActivated(EventArgs e) { base.OnActivated(e); if(cloaked) { PaintNow(); Cloak(false); } }
  void PaintNow() { if(IsHandleCreated) RedrawWindow(Handle,IntPtr.Zero,IntPtr.Zero,0x0185); } // RDW_INVALIDATE|RDW_ERASE|RDW_ALLCHILDREN|RDW_UPDATENOW
  // The first view eases in once the window is fully drawn (a tray start, minimized, skips it).
  // A window that replaces another on a language change skips it: the language animation reveals it instead.
  protected override void OnShown(EventArgs e) {
   base.OnShown(e);
   bool fade=!replacing && Motion.Enabled && WindowState!=FormWindowState.Minimized; if(fade) Opacity=0.01; PaintNow(); Cloak(false); if(fade) Motion.Fade(this);
  }
  bool replacing;
  // After a language change this window replaces the previous one, in the same place and size.
  internal void TakeOver(MainForm previous) {
   replacing=true;
   bool maximized=previous.WindowState==FormWindowState.Maximized;
   StartPosition=FormStartPosition.Manual; Bounds=maximized?previous.RestoreBounds:previous.Bounds;
   if(maximized) WindowState=FormWindowState.Maximized;
  }
  void FitDashboard() {
   if(dashboard.RowStyles.Count<8 || startupContent==null) return;
   // The full layout needs about 750 px. Below that (small laptop screens) the settings drop their explanations
   // (an info mark keeps each one a hover away) and the top rows tighten, so every card fits without scrolling.
   // A pending choice is said in the hint line under the picker, so the card never grows (see UpdateSelection).
   if(choiceRows!=null) choiceRows.RowStyles[3].Height=0;
   int choices=S(ChoicesHeight), access=S(72), actions=S(ActionRowHeight);
   int fixedPart=dashboard.Padding.Vertical+S(FooterHeight)+choices+access+actions;
   // "Roomy" when the full layout fits as it is; the window opens at that height, so no empty band is left.
   bool roomy=ClientSize.Height>=fixedPart+titleBar.Height+S(HeroHeight+SettingsHeight); float open=accessOpen;
   bool compact=!roomy;
   Func<int,int,int> blend=delegate(int a,int b) { return (int)Math.Round(a+(b-a)*open); };
   int[] heights=new int[7];
   heights[0]=0;
   heights[1]=S(HeroHeight);
   heights[3]=choices;
   // Only the settings and access rows move when the detailed test opens; the rest stays put
   // (repainting it every frame is what made the motion stutter), and the detailed list scrolls when it needs more room.
   heights[4]=blend(S(roomy?SettingsHeight:150+SiteModeHeight),0);
   if(siteModeRow!=null && siteModeRow.RowStyles[0].Height!=S(SiteModeHeight)) siteModeRow.RowStyles[0].Height=S(SiteModeHeight);
   int opened=Math.Max(S(260),ClientSize.Height-fixedPart+access-titleBar.Height-heights[1]-4);
   heights[5]=blend(access,opened);
   heights[6]=actions;
   dashboard.SuspendLayout(); startupContent.SuspendLayout(); footerPanel.SuspendLayout();
   try {
    for(int i=0;i<heights.Length;i++) if(dashboard.RowStyles[i].Height!=heights[i]) dashboard.RowStyles[i].Height=heights[i];
    // A short moment (while scaling, or a tiny window) can squeeze the footer to its cell; give it its height back.
    if(footerPanel.Height!=S(FooterHeight)) footerPanel.Height=S(FooterHeight);
    if(settingsHelp!=null) foreach(var help in settingsHelp) help.Visible=!compact && help.Text.Length>0;
    for(int i=0;i<settingsInfo.Length;i++) if(settingsInfo[i]!=null) settingsInfo[i].Visible=compact && settingsHelp!=null && settingsHelp[i].Text.Length>0;
   } finally { startupContent.ResumeLayout(); footerPanel.ResumeLayout(); dashboard.ResumeLayout(); }
  }
  int stateRevision;
  async void RefreshStateAsync() {
   if(stateReadPending || busy || IsDisposed) return;
   stateReadPending=true; int revision=stateRevision;
   try {
    var snapshot=await Task.Run(delegate {
     bool userStart=WindowsIntegration.TrayStartupEnabled(),engineStart;
     using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\GoodbyeDPI")) engineStart=key!=null && Convert.ToInt32(key.GetValue("Start",3))==2;
     int profile=Program.Profile(); var state=ServiceControllerStatus.Stopped; if(profile>=0) using(var service=new ServiceController(Program.ServiceName)) state=service.Status;
     return Tuple.Create(userStart,engineStart,profile,state,profile<0 && Program.ServicePath()!=null);
    });
    if(IsDisposed || Disposing || busy || sizing || revision!=stateRevision) return;
    refreshing=true;
    try {
     bool changed=startup.Checked!=snapshot.Item1 || engineStartup.Checked!=snapshot.Item2 || activeProfile!=snapshot.Item3 || running!=(snapshot.Item3>=0 && snapshot.Item4==ServiceControllerStatus.Running) || transition!=(snapshot.Item3>=0 && snapshot.Item4!=ServiceControllerStatus.Running && snapshot.Item4!=ServiceControllerStatus.Stopped);
     startup.Checked=snapshot.Item1; engineStartup.Checked=snapshot.Item2; quicBlock.Checked=QuicBlock.Wanted; sitesOnly.Checked=SiteList.Wanted; dnsServer.SelectedIndex=DnsChoice.Position; SetTrayVisible(snapshot.Item1);
     if(changed || String.IsNullOrEmpty(status.Text) || snapshot.Item4==ServiceControllerStatus.Running || toggle.State==SessionPill.Mode.Paused) SetServiceState(snapshot.Item3,snapshot.Item4);
     if(snapshot.Item5) detail.Text=L.T("Farklı bir GoodbyeDPI kurulumu bulundu.");
    } finally { refreshing=false; }
    CheckAccessOnOpen();
   } catch(Exception ex) { if(!IsDisposed && !Disposing && !busy) { SetServiceState(-1,ServiceControllerStatus.Stopped); status.Text=L.T("Durum okunamadı"); detail.Text=ex.Message; } }
   finally { stateReadPending=false; if(pendingCommand!=null && !IsDisposed && !Disposing) { string command=pendingCommand; pendingCommand=null; DispatchCommand(command); } }
  }
  void RefreshState() {
   stateRevision++;
   refreshing=true;
   try {
    startup.Checked=WindowsIntegration.TrayStartupEnabled(); SetTrayVisible(startup.Checked);
    using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\GoodbyeDPI")) engineStartup.Checked=key!=null && Convert.ToInt32(key.GetValue("Start",3))==2;
    quicBlock.Checked=QuicBlock.Wanted; sitesOnly.Checked=SiteList.Wanted; dnsServer.SelectedIndex=DnsChoice.Position;
    int active=Program.Profile(); var state=ServiceControllerStatus.Stopped;
    if(active>=0) using(var svc=new ServiceController(Program.ServiceName)) state=svc.Status;
    SetServiceState(active,state);
    if(active<0 && Program.ServicePath()!=null) detail.Text=L.T("Farklı bir GoodbyeDPI kurulumu bulundu.");
   } catch(Exception ex) { SetServiceState(-1,ServiceControllerStatus.Stopped); status.Text=L.T("Durum okunamadı"); detail.Text=ex.Message; }
   finally { refreshing=false; }
  }
  void ShowDiagnostics() {
   try {
    // A window of its own like "Sorun bildir", but not modal: the dashboard stays usable while the output runs.
    // A second click brings the open console to the front instead of opening another one.
    if(!Visible || WindowState==FormWindowState.Minimized) Reveal();
    if(diagnosticsWindow==null || diagnosticsWindow.IsDisposed) { diagnosticsWindow=new EngineConsoleForm(dark); diagnosticsWindow.FormClosed+=delegate { diagnosticsWindow=null; }; CenterOver(diagnosticsWindow); diagnosticsWindow.Show(this); }
    else { if(diagnosticsWindow.WindowState==FormWindowState.Minimized) diagnosticsWindow.WindowState=FormWindowState.Normal; diagnosticsWindow.Activate(); }
   } catch(Exception ex) { ReportError(ex); }
  }
  // CenterParent only works for ShowDialog; a window shown with Show is placed in the middle of this one by hand,
  // kept on the screen this window is on.
  void CenterOver(Form window) {
   var area=Screen.FromControl(this).WorkingArea; var b=Bounds;
   int x=b.Left+(b.Width-window.Width)/2, y=b.Top+(b.Height-window.Height)/2;
   x=Math.Max(area.Left,Math.Min(x,area.Right-window.Width)); y=Math.Max(area.Top,Math.Min(y,area.Bottom-window.Height));
   window.StartPosition=FormStartPosition.Manual; window.Location=new Point(x,y);
  }
  readonly Panel dashboardHost=new Panel();
  void ThemeChanged(object sender,UserPreferenceChangedEventArgs e) { if(IsHandleCreated && !IsDisposed) { try { BeginInvoke((MethodInvoker)delegate { if(!IsDisposed) ApplyTheme(true); }); } catch(InvalidOperationException) {} } }
  bool WindowsDark() { try { using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return key!=null && Convert.ToInt32(key.GetValue("AppsUseLightTheme",1))==0; } catch { return false; } }
  internal void SetThemePreference(string value,bool persist) {
   if(!AppPalette.Valid(value)) throw new ArgumentException(L.T("Geçersiz tema."));
   if(persist) using(var key=Registry.CurrentUser.CreateSubKey(PreferencesKey)) key.SetValue("Theme",value);
   // Picked from the menu: the new theme spreads out of the theme button in a growing circle.
   if(persist && value!=themePreference && themeButton.IsHandleCreated) {
    var origin=PointToClient(themeButton.PointToScreen(new Point(themeButton.Width/2,themeButton.Height/2)));
    ThemeReveal.Run(this,origin,delegate { themePreference=value; ApplyTheme(true); },delegate { return dark?AppPalette.Mint:AppPalette.Accent; });
    return;
   }
   themePreference=value; ApplyTheme(true);
  }
  void ApplyTheme(bool force) {
   bool next=themeOverride??(AppPalette.FollowsWindows(themePreference)?WindowsDark():AppPalette.IsDark(themePreference)); if(!force && next==dark && !SystemInformation.HighContrast) return; dark=next;
   AppPalette.Variant=themeOverride==null?AppPalette.VariantOf(themePreference):"blue"; AppPalette.Dark=dark;
   themeButton.Text=ThemeName(themePreference)+"  ▾"; FitPill(themeButton); tips.SetToolTip(themeButton,L.T("Tema")+": "+ThemeName(themePreference));
   themeButton.SwatchMode=themePreference; themeButton.Invalidate();
   background=AppPalette.Background(dark); surface=AppPalette.Surface(dark); foreground=AppPalette.Text(dark); secondary=Motion.Mix(AppPalette.Muted(dark),foreground,0.2f); border=AppPalette.Border(dark);
   if(SystemInformation.HighContrast) { background=SystemColors.Window; surface=SystemColors.Window; foreground=SystemColors.WindowText; secondary=SystemColors.WindowText; border=SystemColors.WindowText; }
   PaintThemePicker(); PaintSiteMode();
   BackColor=background; PaintControls(this); ShowVersion(); PaintActionGroup(); WindowsIntegration.ThemeCaption(this,dark,background,foreground);
   if(diagnosticsWindow!=null && !diagnosticsWindow.IsDisposed) { ((EngineConsoleForm)diagnosticsWindow).ApplyPalette(dark); }
   PaintAccessChips(); if(accessFull!=null && !accessFull.IsDisposed) accessFull.ApplyPalette(dark);
   if(tray!=null) MenuRenderer.PrepareTree(tray.ContextMenuStrip,surface,foreground,border,0);
   if(pauseMenu.Visible) pauseMenu.Close();
   Invalidate(true);
  }
  // The color behind a control: the card's surface inside a SoftPanel, else the window background.
  Color HostColor(Control control) { for(Control parent=control.Parent;parent!=null;parent=parent.Parent) if(parent is SoftPanel) return surface; return background; }
  void PaintButton(SoftButton button,bool primary) { button.Fill=primary?AppPalette.Accent:surface; button.Ink=primary?AppPalette.AccentInk:foreground; button.Edge=primary?button.Fill:border; if(SystemInformation.HighContrast) { button.Fill=primary?foreground:background; button.Ink=primary?background:foreground; } Color host=background; for(Control parent=button.Parent;parent!=null;parent=parent.Parent) { if(parent is SoftPanel) { host=surface; break; } } button.BackColor=host; button.ForeColor=button.Ink; button.Invalidate(); }
  // Only the first window is cloaked: WinForms recreates the window (e.g. when the taskbar button is turned on or off),
  // and a recreated window must not stay hidden; Reveal cloaks on its own when it brings the window back.
  protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); if(!cloakedOnce) { cloakedOnce=true; Cloak(true); } SetWindowPos(Handle,IntPtr.Zero,0,0,0,0,0x0037); ApplyTheme(true); } // SWP_FRAMECHANGED|NOMOVE|NOSIZE|NOZORDER|NOACTIVATE: recompute the frame without the caption.
  void PaintControls(Control parent) {
   foreach(Control control in parent.Controls) {
    var panel=control as SoftPanel; var button=control as SoftButton;
    control.ForeColor=Convert.ToString(control.Tag)=="muted"?secondary:Convert.ToString(control.Tag)=="accent" && !SystemInformation.HighContrast?(dark?AppPalette.Mint:AppPalette.Accent):foreground;
    if(panel!=null) { panel.Fill=surface; panel.Edge=border; panel.BackColor=background; }
    else if(button!=null) {
     PaintButton(button,false);
     // The quick test button is tinted with the accent at rest, so it reads as the card's action, not a grey square.
     // At rest: a borderless soft accent disc with the arrow in the accent, like a chip; hover deepens it.
     if(button==quickRun && !SystemInformation.HighContrast) { Color tone=dark?AppPalette.Mint:AppPalette.Accent; button.Fill=Motion.Mix(button.BackColor,tone,dark?0.22f:0.14f); button.Edge=button.Fill; button.Ink=tone; button.ForeColor=tone; button.Invalidate(); }
    }
    else if(control is ThemeCheckBox) { var box=(ThemeCheckBox)control; box.Accent=AppPalette.Accent; box.Tick=AppPalette.AccentInk; box.Edge=border; box.Muted=secondary; box.BackColor=HostColor(box); box.Invalidate(); }
    else if(control is NoticeView) { var terms=(NoticeView)control; terms.BackColor=surface; terms.ForeColor=foreground; terms.ThumbColor=secondary; terms.EdgeColor=border; terms.Invalidate(); }
    else if(control is LinkLabel) { var link=(LinkLabel)control; link.LinkColor=link.ActiveLinkColor=link.VisitedLinkColor=SystemInformation.HighContrast?SystemColors.HotTrack:dark?AppPalette.Mint:AppPalette.Accent; link.BackColor=Color.Transparent; }
    else if(control is ComboBox || control is TextBox) control.BackColor=surface;
    else if(control is Label || control is CheckBox || control is TableLayoutPanel || control is FlowLayoutPanel) control.BackColor=Color.Transparent;
    else control.BackColor=background;
    PaintControls(control);
   }
  }
  bool resourcesDisposed;
  protected override void Dispose(bool disposing) {
   if(disposing && !resourcesDisposed) { resourcesDisposed=true; if(diagnosticsWindow!=null) diagnosticsWindow.Dispose(); if(accessFull!=null) accessFull.Dispose(); accessAnim.Dispose(); SystemEvents.UserPreferenceChanged-=ThemeChanged; timer.Dispose(); themeMenu.Dispose(); languageMenu.Dispose(); pauseMenu.Dispose(); if(commands!=null) commands.Dispose(); if(reveal!=null) reveal.Dispose(); if(tray!=null) { tray.Visible=false; tray.ContextMenuStrip.Dispose(); tray.Dispose(); } }
   base.Dispose(disposing);
  }
 }
}
