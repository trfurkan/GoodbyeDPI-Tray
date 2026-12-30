// Tables, flows and menus of the Windows Forms subset in Controls.cs. Copyright 2026 Furkan (trfurkan), Apache License 2.0.
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;

namespace System.Windows.Forms {
 public abstract class TableLayoutStyle {
  internal TableLayoutPanel Owner; SizeType type; float size;
  protected TableLayoutStyle(SizeType type,float size) { this.type=type; this.size=size; }
  public SizeType SizeType { get=>type; set { if(type==value) return; type=value; Owner?.LayoutUp(); } }
  protected float Amount { get=>size; set { if(size==value) return; size=value; Owner?.LayoutUp(); } }
  internal float Value=>size;
 }
 public sealed class RowStyle : TableLayoutStyle { public RowStyle() : base(SizeType.AutoSize,0) { } public RowStyle(SizeType type) : base(type,0) { } public RowStyle(SizeType type,float height) : base(type,height) { } public float Height { get=>Amount; set=>Amount=value; } }
 public sealed class ColumnStyle : TableLayoutStyle { public ColumnStyle() : base(SizeType.AutoSize,0) { } public ColumnStyle(SizeType type) : base(type,0) { } public ColumnStyle(SizeType type,float width) : base(type,width) { } public float Width { get=>Amount; set=>Amount=value; } }
 public sealed class StyleCollection<T> : IEnumerable<T> where T:TableLayoutStyle {
  internal readonly List<T> Items=new(); readonly TableLayoutPanel owner; internal StyleCollection(TableLayoutPanel owner) { this.owner=owner; }
  public int Count=>Items.Count; public T this[int i]=>Items[i]; public void Add(T style) { style.Owner=owner; Items.Add(style); owner.LayoutUp(); } public void Clear()=>Items.Clear();
  public IEnumerator<T> GetEnumerator()=>Items.GetEnumerator(); IEnumerator IEnumerable.GetEnumerator()=>Items.GetEnumerator();
 }
 public sealed class TableLayoutControlCollection : ControlCollection { internal TableLayoutControlCollection(TableLayoutPanel owner) : base(owner) { } public void Add(Control control,int column,int row) { ((TableLayoutPanel)Owner).Cells[control]=(column,row); Add(control); } }
 public class TableLayoutPanel : Panel {
  internal Dictionary<Control,(int Column,int Row)> Cells=new(); readonly Dictionary<Control,int> columnSpans=new(),rowSpans=new(); int columns,rows;
  public TableLayoutPanel() { RowStyles=new(this); ColumnStyles=new(this); }
  protected override ControlCollection MakeControls()=>new TableLayoutControlCollection(this);
  public new TableLayoutControlCollection Controls=>(TableLayoutControlCollection)base.Controls;
  public StyleCollection<RowStyle> RowStyles { get; } public StyleCollection<ColumnStyle> ColumnStyles { get; }
  public int ColumnCount { get=>columns; set { columns=value; LayoutUp(); } } public int RowCount { get=>rows; set { rows=value; LayoutUp(); } }
  public void SetColumnSpan(Control c,int span) { columnSpans[c]=span; LayoutUp(); } public void SetRowSpan(Control c,int span) { rowSpans[c]=span; LayoutUp(); }
  readonly record struct Cell(Control Control,int Column,int Row,int Across,int Down);
  // Each control with its cell; those added without one take the next free cell, row by row.
  List<Cell> Grid(out int width,out int height) {
   var list=new List<Cell>(); var used=new HashSet<(int,int)>(); width=Math.Max(1,columns); height=Math.Max(1,rows);
   foreach(Control c in Controls) if(Cells.TryGetValue(c,out var at)) {
    int a=columnSpans.GetValueOrDefault(c,1), d=rowSpans.GetValueOrDefault(c,1); for(int x=0;x<a;x++) for(int y=0;y<d;y++) used.Add((at.Column+x,at.Row+y));
    if(c.OwnVisible) list.Add(new Cell(c,at.Column,at.Row,a,d)); height=Math.Max(height,at.Row+d); width=Math.Max(width,at.Column+a);
   }
   int next=0; foreach(Control c in Controls) if(c.OwnVisible && !Cells.ContainsKey(c)) {
    int across=Math.Min(width,columnSpans.GetValueOrDefault(c,1));
    while(used.Contains((next%width,next/width)) || next%width+across>width) next++;
    list.Add(new Cell(c,next%width,next/width,across,1)); height=Math.Max(height,next/width+1); next+=across;
   }
   return list;
  }
  static int[] Sizes(int count,IReadOnlyList<TableLayoutStyle> styles,int room,IEnumerable<(int Index,int Span,int Want)> wants,bool fill) {
   var size=new int[count]; float percent=0; int used=0; var kind=new SizeType[count];
   for(int i=0;i<count;i++) { kind[i]=i<styles.Count?styles[i].SizeType:SizeType.AutoSize; if(kind[i]==SizeType.Absolute) size[i]=(int)Math.Round(styles[i].Value); else if(kind[i]==SizeType.Percent) percent+=styles[i].Value; }
   foreach(var w in wants) if(w.Span==1 && (kind[w.Index]==SizeType.AutoSize || (kind[w.Index]==SizeType.Percent && !fill))) size[w.Index]=Math.Max(size[w.Index],w.Want);
   if(!fill) return size;
   for(int i=0;i<count;i++) if(kind[i]!=SizeType.Percent) used+=size[i];
   int left=Math.Max(0,room-used);
   if(percent>0) { int given=0,last=-1; for(int i=0;i<count;i++) if(kind[i]==SizeType.Percent) { size[i]=(int)(left*styles[i].Value/percent); given+=size[i]; last=i; } if(last>=0) size[last]+=left-given; }
   else if(count>0) size[count-1]+=left; // with nothing to share it out, the last one takes what is left
   return size;
  }
  (int[] Columns,int[] Rows) Measure(Size room,bool fill,out List<Cell> grid) {
   grid=Grid(out int w,out int h); var cells=grid.Select(c=>(Cell:c,Want:c.Control.Wanted(room))).ToList();
   return (Sizes(w,ColumnStyles.Items,room.Width,cells.Select(c=>(c.Cell.Column,c.Cell.Across,c.Want.Width+c.Cell.Control.Margin.Horizontal)),fill),
    Sizes(h,RowStyles.Items,room.Height,cells.Select(c=>(c.Cell.Row,c.Cell.Down,c.Want.Height+c.Cell.Control.Margin.Vertical)),fill));
  }
  public override Size GetPreferredSize(Size proposed) { var (a,d)=Measure(proposed,false,out _); return new Size(a.Sum()+Padding.Horizontal,d.Sum()+Padding.Vertical); }
  internal override void ArrangeChildren() {
   if(RowStyles==null) return;
   var room=new Size(Width-Padding.Horizontal,Height-Padding.Vertical); var (across,down)=Measure(room,true,out var grid);
   foreach(var c in grid) {
    int x=Padding.Left+across.Take(c.Column).Sum(), y=Padding.Top+down.Take(c.Row).Sum(), w=across.Skip(c.Column).Take(c.Across).Sum(), h=down.Skip(c.Row).Take(c.Down).Sum(); var m=c.Control.Margin;
    c.Control.Place(Within(c.Control,new Rectangle(x+m.Left,y+m.Top,Math.Max(0,w-m.Horizontal),Math.Max(0,h-m.Vertical))));
   }
  }
  static Rectangle Within(Control c,Rectangle cell) {
   var a=c.Dock switch { DockStyle.Fill=>(AnchorStyles)15,DockStyle.Top=>(AnchorStyles)13,DockStyle.Bottom=>(AnchorStyles)14,DockStyle.Left=>(AnchorStyles)7,DockStyle.Right=>(AnchorStyles)11,_=>c.Anchor };
   var want=c.Wanted(cell.Size); bool l=(a&AnchorStyles.Left)!=0,r=(a&AnchorStyles.Right)!=0,t=(a&AnchorStyles.Top)!=0,b=(a&AnchorStyles.Bottom)!=0;
   int w=l&&r?cell.Width:Math.Min(cell.Width,want.Width), h=t&&b?cell.Height:Math.Min(cell.Height,want.Height);
   return new Rectangle(l?cell.X:r?cell.Right-w:cell.X+(cell.Width-w)/2,t?cell.Y:b?cell.Bottom-h:cell.Y+(cell.Height-h)/2,w,h);
  }
 }
 public class FlowLayoutPanel : Panel {
  public FlowDirection FlowDirection { get; set; } public bool WrapContents { get; set; }=true;
  bool Down=>FlowDirection==FlowDirection.TopDown || FlowDirection==FlowDirection.BottomUp;
  public override Size GetPreferredSize(Size proposed) {
   int w=0,h=0; foreach(Control c in Controls) if(c.OwnVisible) { var s=c.Wanted(proposed); int cw=s.Width+c.Margin.Horizontal, ch=s.Height+c.Margin.Vertical; if(Down) { h+=ch; w=Math.Max(w,cw); } else { w+=cw; h=Math.Max(h,ch); } }
   return new Size(w+Padding.Horizontal,h+Padding.Vertical);
  }
  internal override void ArrangeChildren() {
   int room=Down?Height-Padding.Vertical:Width-Padding.Horizontal, along=0, line=0, thick=0; bool back=FlowDirection==FlowDirection.RightToLeft;
   foreach(Control c in Controls) {
    if(!c.OwnVisible) continue; var s=c.Wanted(new Size(Width,Height)); var m=c.Margin; int length=Down?s.Height+m.Vertical:s.Width+m.Horizontal;
    if(WrapContents && along>0 && along+length>room) { along=0; line+=thick; thick=0; }
    c.Place(Down?new Rectangle(Padding.Left+line+m.Left,Padding.Top+along+m.Top,s.Width,s.Height):new Rectangle(back?Width-Padding.Right-along-m.Right-s.Width:Padding.Left+along+m.Left,Padding.Top+line+m.Top,s.Width,s.Height));
    along+=length; thick=Math.Max(thick,Down?s.Width+m.Horizontal:s.Height+m.Vertical);
   }
  }
 }

 // ---- menus ----
 public class ToolStripItemCollection : IEnumerable {
  internal readonly List<ToolStripItem> Items=new(); readonly ToolStrip owner; internal ToolStripItemCollection(ToolStrip owner) { this.owner=owner; }
  public int Count=>Items.Count; public ToolStripItem this[int i]=>Items[i]; public IEnumerator GetEnumerator()=>Items.ToArray().GetEnumerator();
  public int Add(ToolStripItem item) { Insert(Items.Count,item); return Items.Count-1; }
  public ToolStripItem Add(string text) { var item=new ToolStripMenuItem(text); Add(item); return item; }
  public ToolStripItem Add(string text,Image image,EventHandler click) { var item=new ToolStripMenuItem(text,image,click); Add(item); return item; }
  public void Insert(int at,ToolStripItem item) { item.Owner=owner; Items.Insert(at,item); owner.ItemsChanged(); }
  public int IndexOf(ToolStripItem item)=>Items.IndexOf(item); public bool Contains(ToolStripItem item)=>Items.Contains(item);
  public void Remove(ToolStripItem item) { int i=Items.IndexOf(item); if(i>=0) RemoveAt(i); }
  public void RemoveAt(int i) { Items[i].Owner=null; Items.RemoveAt(i); owner.ItemsChanged(); }
  public void Clear() { while(Items.Count>0) RemoveAt(Items.Count-1); }
 }
 public abstract class ToolStripItem : Component {
  internal Rectangle Area; string text=""; bool enabled=true,available=true; Font font; Color back,fore;
  public ToolStrip Owner { get; internal set; }
  public string Text { get=>text; set { value??=""; if(text==value) return; text=value; Changed(); } }
  public bool Enabled { get=>enabled; set { if(enabled==value) return; enabled=value; Changed(); } }
  public bool Visible { get=>available; set { if(available==value) return; available=value; Changed(); } } public bool Available { get=>available; set=>Visible=value; }
  protected void Changed()=>Owner?.ItemsChanged();
  public bool Selected { get; internal set; } public bool AutoSize { get; set; }=true; public Image Image { get; set; } public object Tag { get; set; } public string Name { get; set; } public string AccessibleDescription { get; set; } public string AccessibleName { get; set; } public AccessibleRole AccessibleRole { get; set; } public string ToolTipText { get; set; } public Padding Margin { get; set; } public Padding Padding { get; set; }
  public Color BackColor { get=>back.IsEmpty?Owner?.BackColor ?? Color.Empty:back; set { back=value; Owner?.Invalidate(); } } public Color ForeColor { get=>fore.IsEmpty?Owner?.ForeColor ?? Color.Empty:fore; set { fore=value; Owner?.Invalidate(); } }
  public Font Font { get=>font ?? Owner?.Font ?? new Font("Segoe UI",9); set=>font=value; }
  public Size Size { get=>Area.Size; set { Area.Size=value; Changed(); } } public int Width { get=>Area.Width; set=>Size=new Size(value,Area.Height); } public int Height { get=>Area.Height; set=>Size=new Size(Area.Width,value); } public Rectangle Bounds=>Area; public Rectangle ContentRectangle=>new(Point.Empty,Area.Size);
  public virtual Size GetPreferredSize(Size room)=>new(TextRenderer.MeasureText(Text,Font).Width+Padding.Horizontal,Font.Height+Padding.Vertical);
  public event EventHandler Click; public void PerformClick()=>Click?.Invoke(this,EventArgs.Empty);
 }
 public class ToolStripLabel : ToolStripItem { public ToolStripLabel(string text="") { Text=text; } }
 public class ToolStripSeparator : ToolStripItem { public override Size GetPreferredSize(Size room)=>new(1,6); }
 public class ToolStripMenuItem : ToolStripItem {
  ToolStripDropDownMenu drop; bool on; public ToolStripMenuItem() : this("") { } public ToolStripMenuItem(string text) : this(text,null,null) { } public ToolStripMenuItem(string text,Image image,EventHandler click) { Text=text; Image=image; if(click!=null) Click+=click; }
  public bool Checked { get=>on; set { if(on==value) return; on=value; Changed(); } }
  public ToolStripDropDown DropDown=>drop??=new ToolStripDropDownMenu { OwnerItem=this }; public ToolStripItemCollection DropDownItems=>DropDown.Items; public bool HasDropDownItems=>drop!=null && drop.Items.Count>0;
  // 20 px of mark margin on the left and room for the arrow on the right, as the Windows menu has.
  public override Size GetPreferredSize(Size room)=>new(TextRenderer.MeasureText(Text,Font).Width+Padding.Horizontal+42,Math.Max(22,Font.Height+4)+Padding.Vertical);
 }
 public class ToolStripControlHost : ToolStripItem { public Control Control { get; } public ToolStripControlHost(Control control) { Control=control; } public override Size GetPreferredSize(Size room)=>Control.Size; }
 public class ToolStrip : Control {
  public ToolStripItemCollection Items { get; } ToolStripRenderer renderer; internal event Action Edited;
  public ToolStrip() { Items=new(this); }
  public ToolStripRenderer Renderer { get=>renderer; set { renderer=value; value?.Begin(this); Invalidate(); } }
  internal virtual void ItemsChanged() { Edited?.Invoke(); }
 }
 public enum ToolStripDropDownCloseReason { AppFocusChange,AppClicked,ItemClicked,Keyboard,CloseCalled }
 public sealed class ToolStripDropDownClosedEventArgs : EventArgs { public ToolStripDropDownCloseReason CloseReason { get; } internal ToolStripDropDownClosedEventArgs(ToolStripDropDownCloseReason why) { CloseReason=why; } }
 public delegate void ToolStripDropDownClosedEventHandler(object sender,ToolStripDropDownClosedEventArgs e);
 // Opens over its form's own picture, so it needs no window (and no say in where the desktop would put one).
 public class ToolStripDropDown : ToolStrip {
  double opacity=1; internal Form Host; internal Control Source; internal ToolStripItem OwnerItem;
  public bool AutoClose { get; set; }=true; public bool DropShadowEnabled { get; set; } public bool ShowItemToolTips { get; set; } public bool TopLevel { get; set; }=true; public double Opacity { get=>opacity; set { opacity=value; Host?.Dirty(); } }
  public event CancelEventHandler Opening; public event EventHandler Opened; public event ToolStripDropDownClosedEventHandler Closed;
  internal bool AskOpening() { var e=new CancelEventArgs(); Opening?.Invoke(this,e); return !e.Cancel; }
  public void Show(Control source,int x,int y)=>Show(source,new Point(x,y));
  public void Show(Control source,Point at) {
   var form=source.Root(); if(form==null) return; if(Host!=null) Close(); if(!AskOpening()) return;
   Source=source; CreateAll(); Arrange(); var p=source.InRoot(at); Open(form,p,source.InRoot(Point.Empty).Y);
  }
  internal void Open(Form form,Point p,int under) {
   var room=form.ClientSize; if(p.Y+Height>room.Height-4) p.Y=under-Height-4>=4?under-Height-4:Math.Max(4,room.Height-Height-4);
   p.X=Math.Max(4,Math.Min(p.X,room.Width-Width-4)); Place(new Rectangle(p,Size)); Host=form; form.Popups.Add(this); SetVisible(true); form.Dirty(); Opened?.Invoke(this,EventArgs.Empty);
  }
  public void Close()=>Close(ToolStripDropDownCloseReason.CloseCalled);
  public void Close(ToolStripDropDownCloseReason why) {
   if(Host==null) return; foreach(ToolStripItem i in Items) { i.Selected=false; if(i is ToolStripMenuItem m && m.HasDropDownItems) m.DropDown.Close(); }
   var form=Host; SetVisible(false); form.Popups.Remove(this); Host=null; form.Dirty(); Closed?.Invoke(this,new(why));
  }
  internal override void ItemsChanged() { base.ItemsChanged(); if(Host!=null) { Arrange(); Host.Dirty(); } }
  internal void Arrange() {
   int y=Padding.Top, widest=Math.Max(0,MinimumSize.Width-Padding.Horizontal);
   foreach(ToolStripItem i in Items) { if(!i.Available) continue; if(i is ToolStripControlHost h) { if(h.Control.Parent!=this) Controls.Add(h.Control); if(i.AutoSize || i.Area.IsEmpty) i.Area.Size=h.Control.Size; } else if(i.AutoSize) i.Area.Size=i.GetPreferredSize(Size.Empty); widest=Math.Max(widest,i.Width+i.Margin.Horizontal); }
   foreach(ToolStripItem i in Items) { if(!i.Available) continue; y+=i.Margin.Top; i.Area.Location=new Point(Padding.Left+i.Margin.Left,y); if(i is ToolStripControlHost h) h.Control.Place(i.Area); else i.Area.Width=widest-i.Margin.Horizontal; y+=i.Height+i.Margin.Bottom; }
   Place(new Rectangle(Location,new Size(widest+Padding.Horizontal,y+Padding.Bottom)));
  }
  public override Size GetPreferredSize(Size proposed) { Arrange(); return Size; }
  internal override void ArrangeChildren() { }
  internal ToolStripItem At(Point p) { foreach(ToolStripItem i in Items) if(i.Available && i.Area.Contains(p)) return i; return null; }
  internal void Select(ToolStripItem item) {
   if(item!=null && (!item.Enabled || item is not ToolStripMenuItem)) item=null; bool changed=false;
   foreach(ToolStripItem i in Items) { if(i.Selected!=(i==item)) { changed=true; i.Selected=i==item; } }
   if(!changed) return; Host?.Dirty();
   foreach(ToolStripItem i in Items) if(i!=item && i is ToolStripMenuItem m && m.HasDropDownItems) m.DropDown.Close();
   if(item is ToolStripMenuItem open && open.HasDropDownItems && Host!=null) { var menu=open.DropDown; menu.Source=Source; if(menu.Renderer==null) menu.Renderer=Renderer; if(!menu.AskOpening()) return; menu.CreateAll(); menu.Arrange(); int x=Right-4; if(x+menu.Width>Host.ClientSize.Width) x=Left-menu.Width+4; menu.Open(Host,new Point(x,Top+item.Area.Y-menu.Padding.Top),Host.ClientSize.Height); }
  }
  internal ToolStripItem Current { get { foreach(ToolStripItem i in Items) if(i.Selected) return i; return null; } }
  internal void Step(int by) { var rows=Items.Items.Where(i=>i is ToolStripMenuItem && i.Enabled && i.Available).ToList(); if(rows.Count==0) return; int at=rows.FindIndex(i=>i.Selected); Select(rows[at<0?(by>0?0:rows.Count-1):(at+by+rows.Count)%rows.Count]); }
  internal void Press(ToolStripItem item) { if(item is not ToolStripMenuItem m || !item.Enabled || m.HasDropDownItems) return; Root()?.CloseMenus(ToolStripDropDownCloseReason.ItemClicked); item.PerformClick(); }
  protected override void OnPaintBackground(PaintEventArgs e) { if(Renderer!=null) Renderer.Background(new ToolStripRenderEventArgs(e.Graphics,this)); else base.OnPaintBackground(e); }
  protected override void OnPaint(PaintEventArgs e) {
   if(Renderer==null) return; var canvas=e.Graphics.Canvas;
   foreach(ToolStripItem i in Items) { if(i is ToolStripControlHost || !i.Available) continue; int saved=canvas.Save(); canvas.Translate(i.Area.X,i.Area.Y); using(var g=new Graphics(canvas)) Renderer.Item(g,i,this); canvas.RestoreToCount(saved); }
   Renderer.Border(new ToolStripRenderEventArgs(e.Graphics,this));
  }
  protected override void Dispose(bool disposing) { if(disposing) { Close(); foreach(ToolStripItem i in Items) i.Dispose(); } base.Dispose(disposing); }
 }
 public class ToolStripDropDownMenu : ToolStripDropDown { public ToolStripDropDownMenu() { Padding=new Padding(3,2,3,2); } public bool ShowCheckMargin { get; set; } public bool ShowImageMargin { get; set; }=true; }
 public class ContextMenuStrip : ToolStripDropDownMenu { }
 public class ToolStripRenderEventArgs : EventArgs { public Graphics Graphics { get; } public ToolStrip ToolStrip { get; } public Rectangle AffectedBounds=>ToolStrip.ClientRectangle; internal ToolStripRenderEventArgs(Graphics g,ToolStrip s) { Graphics=g; ToolStrip=s; } }
 public class ToolStripItemRenderEventArgs : EventArgs { public Graphics Graphics { get; } public ToolStripItem Item { get; } public ToolStrip ToolStrip { get; } internal ToolStripItemRenderEventArgs(Graphics g,ToolStripItem i,ToolStrip s) { Graphics=g; Item=i; ToolStrip=s; } }
 public class ToolStripItemImageRenderEventArgs : ToolStripItemRenderEventArgs { public Image Image=>Item.Image; public Rectangle ImageRectangle=>new(4,(Item.Height-16)/2,16,16); internal ToolStripItemImageRenderEventArgs(Graphics g,ToolStripItem i,ToolStrip s) : base(g,i,s) { } }
 public class ToolStripItemTextRenderEventArgs : ToolStripItemRenderEventArgs { public string Text { get; set; } public Font TextFont { get; set; } public Color TextColor { get; set; } public Rectangle TextRectangle { get; set; } public TextFormatFlags TextFormat { get; set; }=TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix; internal ToolStripItemTextRenderEventArgs(Graphics g,ToolStripItem i,ToolStrip s) : base(g,i,s) { Text=i.Text; TextFont=i.Font; TextColor=i.ForeColor; int left=i is ToolStripMenuItem?i.Padding.Left+22:i.Padding.Left; TextRectangle=new(left,0,i.Width-left-i.Padding.Right,i.Height); } }
 public class ToolStripArrowRenderEventArgs : EventArgs { public Graphics Graphics { get; } public ToolStripItem Item { get; } public Color ArrowColor { get; set; } public Rectangle ArrowRectangle=>new(Item.Width-20,0,16,Item.Height); internal ToolStripArrowRenderEventArgs(Graphics g,ToolStripItem i) { Graphics=g; Item=i; ArrowColor=i.ForeColor; } }
 public class ToolStripSeparatorRenderEventArgs : ToolStripItemRenderEventArgs { internal ToolStripSeparatorRenderEventArgs(Graphics g,ToolStripItem i,ToolStrip s) : base(g,i,s) { } }
 public abstract class ToolStripRenderer {
  internal void Begin(ToolStrip s)=>Initialize(s);
  internal void Background(ToolStripRenderEventArgs e) { OnRenderToolStripBackground(e); OnRenderImageMargin(e); } internal void Border(ToolStripRenderEventArgs e)=>OnRenderToolStripBorder(e);
  internal void Item(Graphics g,ToolStripItem i,ToolStrip s) {
   if(i is ToolStripSeparator) { OnRenderSeparator(new(g,i,s)); return; }
   if(i is ToolStripMenuItem m) { OnRenderMenuItemBackground(new(g,i,s)); if(m.Checked) OnRenderItemCheck(new(g,i,s)); if(m.Image!=null) OnRenderItemImage(new(g,i,s)); if(m.HasDropDownItems) OnRenderArrow(new(g,i)); }
   OnRenderItemText(new(g,i,s));
  }
  protected virtual void Initialize(ToolStrip toolStrip) { }
  protected virtual void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { } protected virtual void OnRenderImageMargin(ToolStripRenderEventArgs e) { } protected virtual void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { } protected virtual void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) { } protected virtual void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { } protected virtual void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) { }
  protected virtual void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)=>e.Graphics.DrawImage(e.Image,e.ImageRectangle);
  protected virtual void OnRenderArrow(ToolStripArrowRenderEventArgs e) { int x=e.ArrowRectangle.X+6, y=e.Item.Height/2; using var pen=new Pen(e.ArrowColor,1.5f); e.Graphics.SmoothingMode=Drawing.Drawing2D.SmoothingMode.AntiAlias; e.Graphics.DrawLines(pen,new[]{new PointF(x,y-4),new PointF(x+4,y),new PointF(x,y+4)}); }
  protected virtual void OnRenderItemText(ToolStripItemTextRenderEventArgs e)=>TextRenderer.DrawText(e.Graphics,e.Text,e.TextFont,e.TextRectangle,e.TextColor,e.TextFormat);
 }
 public class ToolStripProfessionalRenderer : ToolStripRenderer { public bool RoundedEdges { get; set; } }
}
