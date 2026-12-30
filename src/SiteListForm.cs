using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GoodbyeTray {
 // The sites "only blocked sites" covers, by group. One search box finds a site or adds a new one; each group opens and
 // closes, and its switch keeps its sites in or out of the list. The window never writes the list: each change goes
 // to the service (Edit for a site, Group for a group), which checks it again.
 sealed class SiteListForm : Form {
  readonly FieldBox inputField=new FieldBox(false);
  readonly TextBox input;
  readonly SoftButton add=new SoftButton(), close=new SoftButton();
  readonly Label message=new Label(), count=new Label();
  readonly SiteListView list;
  readonly Color surface,ink,muted,edge,accent,background;
  readonly bool contrast;
  bool working;
  // Run a change in the service; true when it was applied. Replaceable so previews and tests never touch the service.
  internal Func<bool,string,bool> Edit=delegate(bool adding,string host) { return UserServiceControl.TryEditSite(adding,host); };
  internal Func<string,bool,bool> Group=delegate(string id,bool on) { return UserServiceControl.TrySetGroup(id,on); };
  internal event Action Changed;
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr window,int message,IntPtr wParam,string lParam);
  internal SiteListForm(bool dark) {
   input=inputField.Box; contrast=SystemInformation.HighContrast;
   background=contrast?SystemColors.Window:AppPalette.Background(dark); surface=contrast?SystemColors.Window:AppPalette.Surface(dark); ink=contrast?SystemColors.WindowText:AppPalette.Text(dark);
   muted=contrast?ink:AppPalette.Muted(dark); edge=contrast?ink:AppPalette.Border(dark); accent=contrast?SystemColors.Highlight:AppPalette.Accent;
   BackColor=background; ForeColor=ink; Font=new Font(Fonts.Ui,10); AutoScaleMode=AutoScaleMode.Dpi; Icon=Program.AppIcon;
   Text=L.T("Engelli siteler"); ClientSize=new Size(640,680); MinimumSize=new Size(520,520); StartPosition=FormStartPosition.CenterParent; MinimizeBox=false; MaximizeBox=false;
   var layout=new TableLayoutPanel { Dock=DockStyle.Fill,Padding=new Padding(24,20,24,18),ColumnCount=1,RowCount=6 };
   foreach(int h in new[]{38,26,52}) layout.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
   layout.RowStyles.Add(new RowStyle(SizeType.Percent,100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute,28)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute,52));
   Controls.Add(layout);
   // The title with the number of sites on the right.
   var head=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty };
   head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); head.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   head.Controls.Add(DialogKit.Title(L.T("Engelli siteler")),0,0);
   count.AutoSize=true; count.Anchor=AnchorStyles.Right; count.ForeColor=muted; count.Margin=new Padding(0,6,2,0); head.Controls.Add(count,1,0);
   layout.Controls.Add(head,0,0);
   layout.Controls.Add(new Label { Text=L.T("GoodbyeDPI yalnızca açık gruplardaki sitelere karışır; diğer siteler normal açılır."),Dock=DockStyle.Fill,ForeColor=muted,AutoEllipsis=true },0,1);
   // One box to find a site or add one: it narrows the list as you type, and Ekle adds a new address.
   var entry=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty };
   entry.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); entry.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,110)); entry.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   inputField.Dock=DockStyle.Fill; inputField.Margin=new Padding(0,6,0,6); inputField.Theme(background,surface,ink,edge,accent); input.Font=new Font(Fonts.Ui,11); input.MaxLength=200; input.AccessibleName=L.T("Site ara veya ekle");
   input.HandleCreated+=delegate { SendMessage(input.Handle,0x1501,(IntPtr)1,L.T("Site ara veya ekle (örnek: site.com)")); }; // EM_SETCUEBANNER
   entry.Controls.Add(inputField,0,0);
   add.Text=L.T("Ekle"); add.Dock=DockStyle.Fill; add.Margin=new Padding(10,6,0,6); Style(add,true); add.Click+=delegate { Change(true,input.Text); }; entry.Controls.Add(add,1,0);
   layout.Controls.Add(entry,0,2);
   list=new SiteListView { Dock=DockStyle.Fill,Margin=new Padding(0,6,0,0) };
   list.Surface=surface; list.Background=background; list.Ink=ink; list.Muted=muted; list.Edge=edge; list.Accent=accent; list.Dark=dark;
   list.Toggle+=delegate(string id,bool on) { ToggleGroup(id,on); };
   list.Remove+=delegate(string host) { Change(false,host); };
   layout.Controls.Add(list,0,3);
   message.Dock=DockStyle.Fill; message.ForeColor=muted; message.AutoEllipsis=true; message.TextAlign=ContentAlignment.MiddleLeft; layout.Controls.Add(message,0,4);
   var actions=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty };
   actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,120)); actions.RowStyles.Add(new RowStyle(SizeType.Percent,100)); layout.Controls.Add(actions,0,5);
   close.Text=L.T("Kapat"); close.Dock=DockStyle.Fill; close.Margin=new Padding(8,8,0,2); Style(close,false); close.Click+=delegate { Close(); }; actions.Controls.Add(close,1,0);
   input.TextChanged+=delegate { if(!working) message.Text=""; list.Filter=input.Text; UpdateAdd(); };
   AcceptButton=add; CancelButton=close;
   Reload();
   FormClosing+=delegate(object sender,FormClosingEventArgs e) { if(working) e.Cancel=true; };
   HandleCreated+=delegate { WindowsIntegration.ThemeCaption(this,dark,BackColor,ForeColor); }; DialogKit.FitScreen(this); Motion.FadeIn(this);
  }
  void Style(SoftButton button,bool primary) { button.BackColor=background; button.Fill=primary?accent:surface; button.Ink=primary?(contrast?SystemColors.HighlightText:AppPalette.AccentInk):ink; button.Edge=primary?accent:edge; }
  // Ekle looks ready only for an address that is not in the list yet.
  void UpdateAdd() { string host=SiteList.Normalize(input.Text); bool fresh=host!=null && Array.IndexOf(SiteList.Hosts,host)<0 && Array.IndexOf(SiteList.Custom,host)<0; Style(add,fresh); add.Invalidate(); }
  internal void ShowCustom() { Reload(); }
  void Reload() {
   string[] custom=SiteList.Custom; string[] off=SiteList.Off;
   list.Load(SiteList.Groups,off,custom);
   int sites=custom.Length; foreach(var group in SiteList.Groups) if(Array.IndexOf(off,group.Id)<0) sites+=group.Services.Length;
   count.Text=sites+L.T(" site açık"); UpdateAdd();
  }
  async void ToggleGroup(string id,bool on) {
   if(working) return;
   working=true; message.ForeColor=muted; message.Text=L.T("Kaydediliyor; GoodbyeDPI bir saniyeliğine yeniden başlayabilir…");
   try {
    bool applied=await Task.Run(delegate { return Group(id,on); });
    if(!applied) throw new InvalidOperationException(L.T("Site listesini değiştirmek için uygulamayı güncel kurucuyla güncelle."));
    message.Text=on?L.T("Grup açıldı."):L.T("Grup kapatıldı; sitelerine artık karışılmıyor."); if(Changed!=null) Changed();
   } catch(Exception ex) { AppInfo.Log("Site grubu: "+ex); message.ForeColor=AppPalette.Danger; message.Text=ex.Message; }
   finally { working=false; if(!IsDisposed) Reload(); }
  }
  async void Change(bool adding,string text) {
   if(working) return;
   string host=SiteList.Normalize(text);
   if(host==null) { message.ForeColor=AppPalette.Danger; message.Text=L.T("Bu bir site adresi gibi görünmüyor. Örnek: site.com"); input.Focus(); return; }
   if(adding && Array.IndexOf(SiteList.All,host)>=0) { message.ForeColor=muted; message.Text=L.T("Bu site zaten listede."); return; }
   string problem=adding?SiteList.OffGroupProblem(host):null;
   if(problem!=null) { message.ForeColor=muted; message.Text=problem; return; }
   working=true; add.Enabled=inputField.Enabled=false; message.ForeColor=muted; message.Text=L.T("Kaydediliyor; GoodbyeDPI bir saniyeliğine yeniden başlayabilir…");
   try {
    bool applied=await Task.Run(delegate { return Edit(adding,host); });
    if(!applied) throw new InvalidOperationException(L.T("Site listesini değiştirmek için uygulamayı güncel kurucuyla güncelle."));
    message.Text=adding?host+L.T(" eklendi."):host+L.T(" kaldırıldı."); if(adding) input.Text="";
    if(Changed!=null) Changed();
   } catch(Exception ex) { AppInfo.Log("Site listesi: "+ex); message.ForeColor=AppPalette.Danger; message.Text=ex.Message; }
   finally { working=false; if(!IsDisposed) { add.Enabled=inputField.Enabled=true; Reload(); input.Focus(); } }
  }
 }
 // The list itself, drawn as one surface: a heading per group (open or closed, with a switch) and under an open one a
 // tag per site with the site's own icon. The search narrows it to the sites whose name or address matches.
 sealed class SiteListView : Control {
  internal Color Surface=Color.White,Background=Color.White,Ink=Color.Black,Muted=Color.Gray,Edge=Color.Silver,Accent=Color.RoyalBlue;
  internal bool Dark;
  internal event Action<string,bool> Toggle;
  internal event Action<string> Remove;
  sealed class Section { internal string Id,Title; internal bool On,Open,Custom; internal List<Item> Items=new List<Item>(); internal Rectangle Head,Switch; }
  sealed class Item { internal string Name,Host,Tip; internal bool Removable; internal Rectangle Box,Cross; }
  readonly List<Section> sections=new List<Section>();
  // Groups the user opened or closed in this window, kept across reloads.
  readonly Dictionary<string,bool> opened=new Dictionary<string,bool>();
  readonly ToolTip tip=new ToolTip { InitialDelay=350 };
  readonly HashSet<string> fetching=new HashSet<string>();
  readonly Dictionary<string,Image> icons=new Dictionary<string,Image>();
  string filter=""; int scroll, content; object hot;
  public SiteListView() {
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
   AccessibleRole=AccessibleRole.List; AccessibleName=L.T("Engelli siteler");
  }
  float F { get { return Math.Max(1f,DeviceDpi/96f); } }
  int S(float px) { return (int)Math.Round(px*F); }
  internal string Filter { set { filter=(value??"").Trim().Replace('\u0130','I').ToLowerInvariant(); scroll=0; Arrange(); Invalidate(); } }
  internal void Load(SiteGroup[] groups,string[] off,string[] custom) {
   sections.Clear();
   foreach(var group in groups) {
    // The +18 group starts closed: nothing is fetched from those sites (their icons) until it is opened.
    var section=new Section { Id=group.Id,Title=group.Title,On=Array.IndexOf(off,group.Id)<0,Open=opened.ContainsKey(group.Id)?opened[group.Id]:group.Id!="adult" };
    foreach(var service in group.Services) section.Items.Add(new Item { Name=service.Name,Host=service.Hosts[0],Tip=String.Join(", ",service.Hosts) });
    sections.Add(section);
   }
   var mine=new Section { Id="custom",Title=L.T("Senin eklediklerin"),On=true,Open=opened.ContainsKey("custom")?opened["custom"]:true,Custom=true };
   foreach(string host in custom) mine.Items.Add(new Item { Name=host,Host=host,Tip=L.T("Kaldırmak için ×"),Removable=true });
   sections.Add(mine);
   Arrange(); Invalidate();
  }
  bool Matches(Item item) { return filter.Length==0 || item.Name.ToLowerInvariant().Contains(filter) || (!item.Removable && item.Tip.ToLowerInvariant().Contains(filter)); }
  // Places headings and tags; with a search every group with a match shows open and the rest are hidden.
  void Arrange() {
   int y=0, width=Width-S(14), row=S(32), gap=S(8);
   foreach(var section in sections) {
    bool any=false; foreach(var item in section.Items) if(Matches(item)) any=true;
    if(filter.Length>0 && !any) { section.Head=Rectangle.Empty; foreach(var item in section.Items) item.Box=Rectangle.Empty; continue; }
    section.Head=new Rectangle(0,y,width,S(40)); section.Switch=new Rectangle(width-S(40),y+S(11),S(34),S(18)); y+=S(40);
    bool open=section.Open || filter.Length>0;
    int x=S(26), line=y+S(2);
    foreach(var item in section.Items) {
     if(!open || !Matches(item)) { item.Box=Rectangle.Empty; continue; }
     int w=S(12)+S(16)+S(8)+TextRenderer.MeasureText(item.Name,Font).Width+(item.Removable?S(24):S(12));
     if(x>S(26) && x+w>width) { x=S(26); line+=row+gap; }
     item.Box=new Rectangle(x,line,w,row); item.Cross=item.Removable?new Rectangle(item.Box.Right-S(22),line+S(7),S(16),S(18)):Rectangle.Empty; x+=w+gap;
    }
    if(open) y=line+row+S(12);
    if(open && section.Custom && section.Items.Count==0) y=line+S(22);
   }
   content=y; scroll=Math.Max(0,Math.Min(scroll,content-Height));
  }
  protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }
  protected override void OnMouseWheel(MouseEventArgs e) { scroll=Math.Max(0,Math.Min(scroll-e.Delta/3,Math.Max(0,content-Height))); Invalidate(); base.OnMouseWheel(e); }
  protected override void OnMouseEnter(EventArgs e) { Focus(); base.OnMouseEnter(e); }
  object HitTest(Point p,out bool onSwitch,out bool onCross) {
   onSwitch=false; onCross=false; p=new Point(p.X,p.Y+scroll);
   foreach(var section in sections) {
    if(section.Head.Contains(p)) { onSwitch=!section.Custom && new Rectangle(section.Switch.X-S(8),section.Head.Y,section.Switch.Width+S(16),section.Head.Height).Contains(p); return section; }
    foreach(var item in section.Items) if(item.Box.Contains(p)) { onCross=item.Removable && item.Cross.Contains(p); return item; }
   }
   return null;
  }
  protected override void OnMouseMove(MouseEventArgs e) {
   bool s,c; var h=HitTest(e.Location,out s,out c);
   if(h!=hot) { hot=h; var item=h as Item; tip.SetToolTip(this,item!=null?item.Tip:null); Invalidate(); }
   Cursor=h is Section || (h is Item && ((Item)h).Removable)?Cursors.Hand:Cursors.Default;
  }
  protected override void OnMouseLeave(EventArgs e) { hot=null; Invalidate(); base.OnMouseLeave(e); }
  protected override void OnMouseUp(MouseEventArgs e) {
   base.OnMouseUp(e); if(e.Button!=MouseButtons.Left) return;
   bool onSwitch,onCross; var h=HitTest(e.Location,out onSwitch,out onCross);
   var section=h as Section;
   if(section!=null) {
    if(onSwitch) { section.On=!section.On; Invalidate(); if(Toggle!=null) Toggle(section.Id,section.On); return; }
    section.Open=!section.Open; opened[section.Id]=section.Open; Arrange(); Invalidate(); return;
   }
   var item=h as Item;
   if(item!=null && item.Removable && Remove!=null) Remove(item.Host);
  }
  protected override void Dispose(bool disposing) { if(disposing) { tip.Dispose(); foreach(var image in icons.Values) if(image!=null) image.Dispose(); } base.Dispose(disposing); }
  // The site's own icon once fetched (from the site itself, the first time its group is open), its first letter till then.
  Image Icon(string host) {
   Image image=Cached(host); if(image!=null || fetching.Contains(host)) return image;
   if(fetching.Add(host)) Task.Run(delegate { return SiteIcons.Fetch(host); }).ContinueWith(delegate(Task<Image> done) {
    if(IsDisposed || !IsHandleCreated) return;
    try { BeginInvoke((MethodInvoker)delegate { if(IsDisposed) return; if(done.Status==TaskStatus.RanToCompletion && done.Result!=null) { icons[host]=done.Result; Invalidate(); } }); } catch(InvalidOperationException) {}
   });
   return null;
  }
  // An icon saved earlier, read from disk once; nothing is fetched (used for groups that are off, too).
  readonly HashSet<string> missing=new HashSet<string>();
  Image Cached(string host) {
   Image image; if(icons.TryGetValue(host,out image)) return image;
   if(missing.Contains(host)) return null;
   image=SiteIcons.Load(host); if(image!=null) icons[host]=image; else missing.Add(host);
   return image;
  }
  static Color Brand(string text) { int hash=0; foreach(char c in text) hash=hash*31+c; float hue=(hash&0x7fffffff)%360; return FromHsl(hue,0.55f,0.5f); }
  static Color FromHsl(float h,float s,float l) {
   float c=(1-Math.Abs(2*l-1))*s, x=c*(1-Math.Abs(h/60%2-1)), m=l-c/2; float r=0,g=0,b=0;
   if(h<60) { r=c; g=x; } else if(h<120) { r=x; g=c; } else if(h<180) { g=c; b=x; } else if(h<240) { g=x; b=c; } else if(h<300) { r=x; b=c; } else { r=c; b=x; }
   return Color.FromArgb((int)((r+m)*255),(int)((g+m)*255),(int)((b+m)*255));
  }
  protected override void OnPaint(PaintEventArgs e) {
   var g=e.Graphics; g.Clear(Background); g.SmoothingMode=SmoothingMode.AntiAlias; g.InterpolationMode=InterpolationMode.HighQualityBicubic;
   g.TranslateTransform(0,-scroll);
   var bold=Fonts.Get(Fonts.Ui.Name,10.5f,FontStyle.Bold); var small=Fonts.Get(Fonts.Ui.Name,9f);
   foreach(var section in sections) {
    if(section.Head.IsEmpty) continue;
    var head=section.Head; bool hotHead=hot==section;
    if(hotHead) using(var path=ThemePicker.Round(new Rectangle(head.X,head.Y+S(2),head.Width,head.Height-S(4)),S(8))) using(var brush=new SolidBrush(Motion.Mix(Background,Ink,0.05f))) g.FillPath(brush,path);
    // A chevron that points down when the group is open.
    bool open=section.Open || filter.Length>0; float cx=head.X+S(10), cy=head.Y+head.Height/2f, k=S(4);
    using(var pen=new Pen(Muted,Math.Max(1.5f,1.6f*F)) { StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round })
     g.DrawLines(pen,open?new[]{new PointF(cx-k,cy-k/2),new PointF(cx,cy+k/2),new PointF(cx+k,cy-k/2)}:new[]{new PointF(cx-k/2,cy-k),new PointF(cx+k/2,cy),new PointF(cx-k/2,cy+k)});
    Color titleInk=section.On?Ink:Motion.Mix(Background,Ink,0.5f);
    int titleWidth=TextRenderer.MeasureText(g,section.Title,bold,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix).Width;
    DrawLabel(g,section.Title,bold,new Rectangle(head.X+S(26),head.Y,titleWidth+S(4),head.Height),titleInk,TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
    string note=section.Custom?section.Items.Count+"/"+SiteList.MaxCustom:section.Items.Count.ToString();
    DrawLabel(g,"·  "+note,small,new Rectangle(head.X+S(26)+titleWidth+S(8),head.Y,S(120),head.Height),Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
    if(!section.Custom) DrawSwitch(g,section.Switch,section.On);
    if(!open) continue;
    if(section.Custom && section.Items.Count==0) { DrawLabel(g,L.T("Henüz site eklemedin. Yukarıya bir adres yazıp ekleyebilirsin."),small,new Point(head.X+S(26),head.Bottom+S(2)),Muted,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix); continue; }
    foreach(var item in section.Items) {
     if(item.Box.IsEmpty) continue;
     var box=item.Box; bool hotItem=hot==item;
     using(var path=ThemePicker.Round(box,box.Height/2)) {
      using(var brush=new SolidBrush(hotItem?Motion.Mix(Surface,Ink,0.06f):Surface)) g.FillPath(brush,path);
      using(var pen=new Pen(Motion.Mix(Surface,Ink,0.13f),1f)) g.DrawPath(pen,path);
     }
     var iconBox=new Rectangle(box.X+S(10),box.Y+(box.Height-S(16))/2,S(16),S(16));
     // A search shows matches of closed groups too; those sites are still not contacted.
     var image=section.On && section.Open?Icon(item.Host):Cached(item.Host);
     if(image!=null) g.DrawImage(image,iconBox);
     else using(var brush=new SolidBrush(Brand(item.Name))) {
      g.FillEllipse(brush,iconBox);
      DrawLabel(g,item.Name.Substring(0,1).ToUpperInvariant(),Fonts.Get(Fonts.Ui.Name,7.5f,FontStyle.Bold),iconBox,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
     }
     Color nameInk=section.On?Ink:Motion.Mix(Surface,Ink,0.45f);
     DrawLabel(g,item.Name,Font,new Rectangle(iconBox.Right+S(8),box.Y,box.Right-iconBox.Right-S(8),box.Height),nameInk,TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
     if(item.Removable) DrawLabel(g,"×",Fonts.Get(Fonts.Ui.Name,11f),item.Cross,hotItem?Ink:Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
    }
   }
   g.ResetTransform();
   // A thin scroll mark on the right edge when the list is longer than the window.
   if(content>Height) {
    int track=Height-S(8), thumb=Math.Max(S(30),track*Height/content), top=S(4)+(track-thumb)*scroll/Math.Max(1,content-Height);
    using(var path=ThemePicker.Round(new Rectangle(Width-S(5),top,S(3),thumb),S(2))) using(var brush=new SolidBrush(Motion.Mix(Background,Ink,0.25f))) g.FillPath(brush,path);
   }
  }
  // TextRenderer ignores the scroll offset unless asked to keep it; without this the text stays put while the shapes move.
  static void DrawLabel(Graphics g,string text,Font font,Rectangle r,Color color,TextFormatFlags flags) { TextRenderer.DrawText(g,text,font,r,color,flags|TextFormatFlags.PreserveGraphicsTranslateTransform|TextFormatFlags.PreserveGraphicsClipping); }
  static void DrawLabel(Graphics g,string text,Font font,Point p,Color color,TextFormatFlags flags) { TextRenderer.DrawText(g,text,font,p,color,flags|TextFormatFlags.PreserveGraphicsTranslateTransform|TextFormatFlags.PreserveGraphicsClipping); }
  void DrawSwitch(Graphics g,Rectangle r,bool on) {
   using(var path=ThemePicker.Round(r,r.Height/2)) using(var brush=new SolidBrush(on?Accent:Motion.Mix(Background,Ink,0.18f))) g.FillPath(brush,path);
   int d=r.Height-S(4); var knob=new Rectangle(on?r.Right-d-S(2):r.X+S(2),r.Y+S(2),d,d);
   using(var brush=new SolidBrush(on?AppPalette.AccentInk:Color.White)) g.FillEllipse(brush,knob);
  }
 }
}
