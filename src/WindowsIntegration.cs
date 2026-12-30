using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Shell;
namespace GoodbyeTray {
 class GitHubProfileLink : LinkLabel {
  public GitHubProfileLink() { Padding=new Padding(28,0,0,0); }
  protected override void OnPaint(PaintEventArgs e) {
   base.OnPaint(e);
   var saved=e.Graphics.Save(); e.Graphics.TranslateTransform(1,(Height-20)/2f); e.Graphics.ScaleTransform(20f/24,20f/24); e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   Color background=Parent==null?SystemColors.Window:Parent.BackColor; for(Control host=Parent;host!=null;host=host.Parent) if(host.BackColor.A==255) { background=host.BackColor; break; }
   using(var ink=new SolidBrush(LinkColor)) using(var cutout=new SolidBrush(background)) {
    e.Graphics.FillEllipse(ink,0,0,24,24);
    using(var cat=new System.Drawing.Drawing2D.GraphicsPath()) {
     cat.AddBezier(5,10,4,7,5,4,6,4); cat.AddLine(6,4,10,6); cat.AddBezier(10,6,11,5,13,5,14,6); cat.AddLine(14,6,18,4); cat.AddBezier(18,4,19,5,20,8,19,10);
     cat.AddBezier(19,10,21,16,17,18,14,18); cat.AddBezier(14,18,16,19,16,22,16,24); cat.AddLine(16,24,9,24); cat.AddLine(9,24,9,20);
     cat.AddBezier(9,20,5,22,4,17,2,17); cat.AddBezier(2,17,5,16,5,20,9,18); cat.AddBezier(9,18,4,18,3,13,5,10); cat.CloseFigure(); e.Graphics.FillPath(cutout,cat);
    }
   }
   e.Graphics.Restore(saved);
  }
 }
 static class ProjectLinks {
  internal static LinkLabel Create(string text,string url,Color color,bool githubIcon=false) {
   LinkLabel link=githubIcon?(LinkLabel)new GitHubProfileLink():new LinkLabel();
   link.Text=(githubIcon?"":"↗  ")+text; link.AutoSize=false; link.Height=32; link.LinkColor=link.ActiveLinkColor=link.VisitedLinkColor=color; link.LinkBehavior=LinkBehavior.HoverUnderline; link.AccessibleName=text+L.T(" — tarayıcıda aç"); link.Tag=url; link.TextAlign=ContentAlignment.MiddleLeft;
   link.LinkClicked+=delegate { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute=true }); } catch(Exception ex) { AppInfo.Log(ex.ToString()); AppMessage.Show(link.FindForm(),L.T("Bağlantı açılamadı. Adresi tarayıcına yazabilirsin:\n")+url,L.T("Bağlantı"),MessageBoxButtons.OK,MessageBoxIcon.Information); } }; return link;
  }
 }
 static class AppPalette {
  internal static readonly Color Danger=Color.FromArgb(159,57,65);
  // A theme is a brightness (follow Windows, light or dark) and a color; it is saved as "brightness/color", e.g. "dark/cyan".
  // Variant is the color in use and Dark the brightness in use; every window reads its tones through the helpers below.
  internal static string Variant="blue";
  internal static bool Dark=true;
  internal static readonly string[] Colors={"blue","cyan","rose","orange","green","amber"};
  internal static readonly string[] Brightnesses={"system","light","dark"};
  // Names saved by earlier versions; they still work and map onto a brightness and a color.
  internal static readonly string[] Modes={"light","black","ocean","sakura","sunset","android","champagne","system"};
  static readonly string[] LegacyBrightness={"light","dark","dark","dark","dark","dark","light","system"}, LegacyColor={"blue","blue","cyan","rose","orange","green","amber","blue"};
  internal static bool Valid(string mode) { string b,c; return Split(mode,out b,out c); }
  // Unknown names (removed themes too) read as dark blue, the default.
  internal static bool Split(string mode,out string brightness,out string color) {
   brightness="dark"; color="blue"; if(mode==null) return false;
   int legacy=Array.IndexOf(Modes,mode); if(legacy>=0) { brightness=LegacyBrightness[legacy]; color=LegacyColor[legacy]; return true; }
   int slash=mode.IndexOf('/'); if(slash<0) return false;
   string b=mode.Substring(0,slash), c=mode.Substring(slash+1);
   if(Array.IndexOf(Brightnesses,b)<0 || Array.IndexOf(Colors,c)<0) return false;
   brightness=b; color=c; return true;
  }
  internal static string Join(string brightness,string color) { return brightness+"/"+color; }
  internal static bool IsDark(string mode) { string b,c; Split(mode,out b,out c); return b=="dark"; }
  internal static bool FollowsWindows(string mode) { string b,c; Split(mode,out b,out c); return b=="system"; }
  // Light or dark as shown now: a theme that follows Windows reads Windows' own setting.
  internal static bool ShowsDark(string mode) { return FollowsWindows(mode)?WindowsDark():IsDark(mode); }
  // Background, surface, text, muted, border, selection, console; then accent and the text color on it.
  static readonly int[] Light={0xEFF4FC,0xF8FAFF,0x0D1F45,0x506384,0xCEDAEE,0xE2EDFF,0xF7F9FD,0x144EE0,0xFFFFFF},   // Aydınlık
   Black={0x060608,0x141418,0xF0F0F4,0x9EA0AA,0x2A2A30,0x1E263C,0x000000,0x144EE0,0xFFFFFF},                       // Karanlık
   Ocean={0x0B1219,0x14222D,0xE0F2FE,0x94B4C8,0x25394A,0x123A4A,0x070D13,0x06B6D4,0x04131A},                       // Okyanus
   Sakura={0x130F14,0x221A24,0xFCE7F3,0xC9A9BC,0x3E2E41,0x4A2033,0x0B080C,0xF43F5E,0xFFFFFF},                      // Sakura
   Sunset={0x16120F,0x261E19,0xFFEDD5,0xC9AE96,0x433429,0x4A2A12,0x0D0A08,0xF97316,0x1A0E05},                      // Güneş Batımı
   Android={0x0D1610,0x16261D,0xECFDF5,0x9CC7B0,0x2A4535,0x123D2C,0x070D09,0x10B981,0x04140C},                     // Android
   Champagne={0xF7F5F0,0xFFFFFF,0x292524,0x6B645F,0xE7E2D8,0xFDF0DC,0xFBFAF7,0xD97706,0x1C1917},                   // Şampanya (light)
   // The other colors in light: a neutral light base with the color's accent and a selection tinted by it.
   LightCyan={0xF3F6F8,0xFFFFFF,0x0F1D26,0x53636E,0xD6E0E6,0xD9F2F7,0xF8FAFB,0x0891B2,0xFFFFFF},
   LightRose={0xF8F4F6,0xFFFFFF,0x2A1520,0x6E5662,0xE7DADF,0xFCE4EA,0xFBF9FA,0xE11D48,0xFFFFFF},
   LightOrange={0xF8F5F2,0xFFFFFF,0x2A1A10,0x6E5E52,0xE7DED6,0xFDE9D9,0xFBF9F7,0xEA580C,0xFFFFFF},
   LightGreen={0xF2F7F4,0xFFFFFF,0x0F2218,0x52685B,0xD5E3DA,0xD9F3E8,0xF8FBF9,0x059669,0xFFFFFF},
   // Champagne in dark: the dark base with its amber accent.
   DarkAmber={0x0C0A08,0x1A1612,0xFDF6EC,0xB8AA98,0x372E24,0x3A2A10,0x060504,0xF59E0B,0x1C1917};
  static int[] Set(bool dark) {
   if(dark) switch(Variant) { case "cyan": return Ocean; case "rose": return Sakura; case "orange": return Sunset; case "green": return Android; case "amber": return DarkAmber; default: return Black; }
   switch(Variant) { case "cyan": return LightCyan; case "rose": return LightRose; case "orange": return LightOrange; case "green": return LightGreen; case "amber": return Champagne; default: return Light; }
  }
  // A color's accent in light or dark, for the color dots of the theme picker.
  internal static Color AccentOf(string color,bool dark) { string was=Variant; Variant=color; try { return Pick(dark,7); } finally { Variant=was; } }
  internal static Color BackgroundOf(string color,bool dark) { string was=Variant; Variant=color; try { return Pick(dark,0); } finally { Variant=was; } }
  static Color Pick(bool dark,int slot) { return Color.FromArgb(unchecked((int)0xFF000000)|Set(dark)[slot]); }
  internal static Color Background(bool dark) { return Pick(dark,0); }
  internal static Color Surface(bool dark) { return Pick(dark,1); }
  internal static Color Text(bool dark) { return Pick(dark,2); }
  internal static Color Muted(bool dark) { return Pick(dark,3); }
  internal static Color Border(bool dark) { return Pick(dark,4); }
  internal static Color Selection(bool dark) { return Pick(dark,5); }
  internal static Color Console(bool dark) { return Pick(dark,6); }
  // Light accents (cyan, orange, green, amber) carry dark text instead of white.
  internal static Color Accent { get { return Pick(Dark,7); } }
  internal static Color AccentInk { get { return Pick(Dark,8); } }
  // Links on dark backgrounds: the theme's own accent, a lighter blue on the blue theme.
  internal static Color Mint { get { return Variant=="blue"?Color.FromArgb(127,174,255):Accent; } }
  // Sets the color and brightness every window paints with, from a saved theme.
  internal static bool Use(string mode) { Variant=VariantOf(mode); Dark=ShowsDark(mode); return Dark; }
  // Dark blue unless the user picked something else; read here too for windows that open before the main one.
  // Themes that were removed (Lacivert, Mor, Titanyum, Saf Bulut, Gümüş Buz, Siber Grafit) also fall back to it.
  internal static string SavedTheme() { return StoredTheme() ?? "dark/blue"; }
  // The saved theme, or null when the user never had one (a first install).
  internal static string StoredTheme() {
   try { using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\GoodbyeDPITray")) { string saved=key==null?null:key.GetValue("Theme") as string; if(saved==null) return null; return Valid(saved)?saved:"dark/blue"; } }
   catch { return null; }
  }
  internal static bool WindowsDark() {
   try { using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return key!=null && Convert.ToInt32(key.GetValue("AppsUseLightTheme",1))==0; }
   catch { return false; }
  }
  internal static string VariantOf(string mode) { string b,c; Split(mode,out b,out c); return c; }
 }
 // The theme picker under the theme button: three buttons for the brightness (follow Windows, light, dark), a row of
 // color dots shown as they look in the current brightness, and the chosen theme's name. A click picks at once.
 sealed class ThemePicker : Control {
  internal Color Surface=Color.White,Ink=Color.Black,Muted=Color.Gray,Edge=Color.Silver,Accent=Color.RoyalBlue,AccentInk=Color.White;
  internal bool Dark;
  internal event Action<string> Picked;
  string brightness="dark",color="blue";
  int hover=-1; // 0..2 brightness buttons, 10..15 color dots
  readonly ToolTip tip=new ToolTip { InitialDelay=350 };
  // The choice is marked so it cannot be missed: the brightness highlight slides to the new button, the ring slides to
  // the new color, and the chosen dot grows with a check mark in it (pop runs 0 to 1 with a small overshoot).
  readonly Tween slide,ring,pop,swap;
  // The theme the name label showed before the last pick; while swap runs 0 to 1 it slides out as the new one slides in.
  string oldBrightness="dark",oldColor="blue";
  // Set from outside (the theme changed elsewhere): the marks move there at once, without the slide.
  internal string Mode { set {
   string b,c; AppPalette.Split(value,out b,out c); if(b==brightness && c==color) return;
   brightness=b; color=c; oldBrightness=b; oldColor=c; slide.Jump(Array.IndexOf(AppPalette.Brightnesses,b)); ring.Jump(Array.IndexOf(AppPalette.Colors,c)); pop.Jump(1); swap.Jump(1);
  } }
  public ThemePicker() {
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
   slide=new Tween(this,2); ring=new Tween(this,0); pop=new Tween(this,1); swap=new Tween(this,1);
   Cursor=Cursors.Hand; AccessibleRole=AccessibleRole.Grouping; AccessibleName=L.T("Tema");
  }
  float F { get { return Math.Max(1f,DeviceDpi/96f); } }
  int S(float px) { return (int)Math.Round(px*F); }
  internal Size Preferred { get { return new Size(S(300),S(240)); } }
  Rectangle Segment(int i) { int pad=S(14), w=(Width-pad*2)/3; return new Rectangle(pad+i*w,S(66),w,S(36)); }
  Rectangle Dot(int i) { int pad=S(18), d=S(26), gap=(Width-pad*2-d*6)/5; return new Rectangle(pad+i*(d+gap),S(140),d,d); }
  int HitTest(Point p) {
   for(int i=0;i<3;i++) if(Segment(i).Contains(p)) return i;
   for(int i=0;i<6;i++) { var r=Dot(i); r.Inflate(S(5),S(5)); if(r.Contains(p)) return 10+i; }
   return -1;
  }
  protected override void OnMouseMove(MouseEventArgs e) {
   int h=HitTest(e.Location); if(h==hover) return; hover=h; Invalidate();
   tip.SetToolTip(this,h>=10?MainForm.ColorName(AppPalette.Colors[h-10]):h>=0?MainForm.BrightnessName(AppPalette.Brightnesses[h]):null);
  }
  protected override void OnMouseLeave(EventArgs e) { hover=-1; Invalidate(); base.OnMouseLeave(e); }
  protected override void OnMouseUp(MouseEventArgs e) {
   base.OnMouseUp(e); if(e.Button!=MouseButtons.Left) return;
   int h=HitTest(e.Location); if(h<0) return;
   string b=h<10?AppPalette.Brightnesses[h]:brightness, c=h>=10?AppPalette.Colors[h-10]:color;
   if(b==brightness && c==color) return;
   if(b!=brightness) slide.To(Array.IndexOf(AppPalette.Brightnesses,b),300);
   if(c!=color) { ring.To(Array.IndexOf(AppPalette.Colors,c),320); pop.Jump(0); pop.To(1,480); }
   oldBrightness=brightness; oldColor=color; swap.Jump(0); swap.To(1,420);
   brightness=b; color=c; Invalidate();
   if(Picked!=null) Picked(AppPalette.Join(b,c));
  }
  protected override void Dispose(bool disposing) { if(disposing) tip.Dispose(); base.Dispose(disposing); }
  internal static GraphicsPath Round(Rectangle r,int radius) { var p=new GraphicsPath(); int d=Math.Min(radius*2,Math.Min(r.Width,r.Height)); p.AddArc(r.X,r.Y,d,d,180,90); p.AddArc(r.Right-d,r.Y,d,d,270,90); p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.X,r.Bottom-d,d,d,90,90); p.CloseFigure(); return p; }
  protected override void OnPaint(PaintEventArgs e) {
   var g=e.Graphics; g.Clear(Surface); g.SmoothingMode=SmoothingMode.AntiAlias;
   var title=Fonts.Get(Fonts.Ui.Name,16f,FontStyle.Bold); var label=Fonts.Get(Fonts.Ui.Name,9f); var small=Fonts.Get(Fonts.Ui.Name,8.5f);
   // A large title across the top, centered like a header.
   TextRenderer.DrawText(g,L.T("Tema"),title,new Rectangle(0,S(12),Width,S(40)),Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
   // Brightness: a track with three buttons and an accent highlight that slides to the chosen one.
   var track=Rectangle.Union(Segment(0),Segment(2));
   using(var path=Round(track,S(10))) using(var brush=new SolidBrush(Motion.Mix(Surface,Ink,0.07f))) g.FillPath(brush,path);
   float at=Math.Max(0,Math.Min(2,slide.Value)); int low=(int)Math.Floor(at), high=Math.Min(2,low+1); float part=at-low;
   var from=Segment(low); var toward=Segment(high);
   for(int i=0;i<3;i++) if(hover==i && Math.Abs(at-i)>0.5f) { var seg=Segment(i); seg.Inflate(-S(3),-S(3)); using(var path=Round(seg,S(8))) using(var brush=new SolidBrush(Motion.Mix(Surface,Ink,0.12f))) g.FillPath(brush,path); }
   var pill=new Rectangle((int)Math.Round(from.X+(toward.X-from.X)*part),from.Y,from.Width,from.Height); pill.Inflate(-S(3),-S(3));
   using(var path=Round(pill,S(8))) {
    using(var glow=new Pen(Color.FromArgb(70,Accent),S(4))) g.DrawPath(glow,path);
    using(var brush=new SolidBrush(Accent)) g.FillPath(brush,path);
   }
   for(int i=0;i<3;i++) {
    var seg=Segment(i); seg.Inflate(-S(3),-S(3));
    // The text turns to the accent's own ink as the highlight passes under it.
    Color ink=Motion.Mix(Ink,AccentInk,1-Math.Min(1,Math.Abs(at-i))); string name=MainForm.BrightnessName(AppPalette.Brightnesses[i]);
    var font=AppPalette.Brightnesses[i]==brightness?Fonts.Get(Fonts.Ui.Name,9f,FontStyle.Bold):label;
    int textWidth=TextRenderer.MeasureText(g,name,font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix).Width, icon=S(14), total=icon+S(6)+textWidth;
    int x=seg.X+Math.Max(0,(seg.Width-total)/2), cy=seg.Y+seg.Height/2;
    DrawIcon(g,i,new RectangleF(x,cy-icon/2f,icon,icon),ink);
    TextRenderer.DrawText(g,name,font,new Rectangle(x+icon+S(6),seg.Y,Math.Max(1,seg.Right-x-icon-S(6)),seg.Height),ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
   }
   TextRenderer.DrawText(g,L.T("Renk"),small,new Rectangle(0,S(112),Width,S(18)),Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
   // Colors: each dot is the color's accent in the brightness shown now. The chosen one is larger with a check mark
   // in it and a thick ring around it; a dot under the mouse only grows a little, so it never looks chosen.
   int chosen=Array.IndexOf(AppPalette.Colors,color); float p=pop.Value, grow=p>=1?1:(float)(p+Math.Sin(Math.PI*p)*0.3);
   for(int i=0;i<6;i++) {
    var dot=Dot(i); string c=AppPalette.Colors[i]; Color fill=AppPalette.AccentOf(c,Dark);
    float scale=i==chosen?1+0.24f*grow:hover==10+i?1.1f:1f, d=dot.Width*scale, cx=dot.X+dot.Width/2f, cy=dot.Y+dot.Height/2f;
    using(var brush=new SolidBrush(fill)) g.FillEllipse(brush,cx-d/2,cy-d/2,d,d);
    if(i==chosen && grow>0.05f) {
     // The check is white on dark colors and nearly black on light ones.
     Color mark=fill.GetBrightness()>0.62f?Color.FromArgb(28,25,23):Color.White; float k=d*0.2f*Math.Min(1,grow);
     using(var pen=new Pen(mark,Math.Max(2f,S(2.4f))) { StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round })
      g.DrawLines(pen,new[]{new PointF(cx-k*1.15f,cy+k*0.05f),new PointF(cx-k*0.25f,cy+k*0.95f),new PointF(cx+k*1.3f,cy-k*0.85f)});
    }
   }
   // The ring slides from the old color to the new one.
   float rat=Math.Max(0,Math.Min(5,ring.Value)); int rl=(int)Math.Floor(rat), rh=Math.Min(5,rl+1); float rp=rat-rl;
   var ra=Dot(rl); var rb=Dot(rh); float rcx=ra.X+ra.Width/2f+((rb.X+rb.Width/2f)-(ra.X+ra.Width/2f))*rp, rcy=ra.Y+ra.Height/2f, rr=ra.Width*1.24f/2+S(5);
   using(var pen=new Pen(Ink,S(2.5f))) g.DrawEllipse(pen,rcx-rr,rcy-rr,rr*2,rr*2);
   DrawName(g);
  }
  // The chosen theme, set plainly under the dots: the brightness in small spaced capitals, the color's name large
  // under it, and a short line in the color. On a pick the old name slides up and fades while the new one rises in.
  void DrawName(Graphics g) {
   float t=swap.Value; var area=new Rectangle(0,S(178),Width,S(58));
   var clip=g.Clip; g.SetClip(area,CombineMode.Intersect);
   if(t<1) NameLine(g,area,oldBrightness,oldColor,1-t,-t*S(16));
   NameLine(g,area,brightness,color,t,(1-t)*S(16));
   g.Clip=clip;
  }
  void NameLine(Graphics g,Rectangle area,string b,string c,float shown,float shift) {
   if(shown<=0.01f) return;
   int y=(int)Math.Round(area.Y+shift); var flags=TextFormatFlags.HorizontalCenter|TextFormatFlags.Top|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding;
   // Spaced capitals, drawn as smooth shapes: small letters drawn one by one as text came out jagged.
   string over=MainForm.BrightnessName(b).ToUpper(L.Culture);
   using(var caps=new GraphicsPath()) {
    var family=Fonts.Get(Fonts.Ui.Name,10f,FontStyle.Bold).FontFamily; float em=8.5f*DeviceDpi/72f, space=em*0.22f, x=0;
    using(var format=(StringFormat)StringFormat.GenericTypographic.Clone()) {
     format.FormatFlags|=StringFormatFlags.MeasureTrailingSpaces;
     foreach(char letter in over) {
      using(var one=new GraphicsPath()) {
       one.AddString(letter.ToString(),family,(int)FontStyle.Bold,em,new PointF(x,0),format);
       var box=one.GetBounds(); caps.AddPath(one,false);
       x+=letter==' '?em*0.3f:(box.Width>0?box.Right-x:em*0.3f)+space;
      }
     }
    }
    var all=caps.GetBounds();
    using(var place=new Matrix()) { place.Translate((Width-all.Width)/2f-all.X,y+S(1)-all.Y); caps.Transform(place); }
    var smooth=g.SmoothingMode; g.SmoothingMode=SmoothingMode.AntiAlias;
    using(var brush=new SolidBrush(Motion.Mix(Surface,Muted,shown))) g.FillPath(brush,caps);
    g.SmoothingMode=smooth;
   }
   var big=Fonts.Get(Fonts.Ui.Name,15f,FontStyle.Bold); string name=MainForm.ColorName(c);
   int nameHeight=TextRenderer.MeasureText(g,name,big,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix).Height;
   TextRenderer.DrawText(g,name,big,new Rectangle(0,y+S(14),Width,nameHeight+S(2)),Motion.Mix(Surface,Ink,shown),flags);
   // The short line in the color under the name.
   int line=S(24), top=y+S(14)+nameHeight+S(5);
   using(var brush=new SolidBrush(Motion.Mix(Surface,AppPalette.AccentOf(c,Dark),shown))) g.FillRectangle(brush,(Width-line)/2,top,line,Math.Max(2,S(2.5f)));
  }
  // A crescent as one outline of two arcs: the moon's circle away from the bite, then the bite's circle back inside it.
  // A region with the bite cut out is never anti-aliased, so its edge came out jagged.
  static GraphicsPath Crescent(float ax,float ay,float ar,float bx,float by,float br) {
   var path=new GraphicsPath(); float dx=bx-ax, dy=by-ay, d=(float)Math.Sqrt(dx*dx+dy*dy);
   if(d<=0.01f || d>=ar+br || d<=Math.Abs(ar-br)) { path.AddEllipse(ax-ar,ay-ar,ar*2,ar*2); return path; }
   float along=(ar*ar-br*br+d*d)/(2*d), h=(float)Math.Sqrt(Math.Max(0,ar*ar-along*along));
   float px=ax+along*dx/d, py=ay+along*dy/d, ox=-dy/d*h, oy=dx/d*h;
   float x1=px+ox, y1=py+oy, x2=px-ox, y2=py-oy;
   double toward=Math.Atan2(dy,dx)*180/Math.PI;
   double a1=Math.Atan2(y1-ay,x1-ax)*180/Math.PI, a2=Math.Atan2(y2-ay,x2-ax)*180/Math.PI;
   double b2=Math.Atan2(y2-by,x2-bx)*180/Math.PI, b1=Math.Atan2(y1-by,x1-bx)*180/Math.PI;
   // On the moon's circle the arc that stays away from the bite; on the bite's circle the arc that faces the moon.
   float outer=Sweep(a1,a2,toward,false), inner=Sweep(b2,b1,toward+180,true);
   path.AddArc(ax-ar,ay-ar,ar*2,ar*2,(float)a1,outer);
   path.AddArc(bx-br,by-br,br*2,br*2,(float)b2,inner);
   path.CloseFigure(); return path;
  }
  // Of the two ways round from one angle to another, the one whose middle is nearest to (or furthest from) a direction.
  static float Sweep(double from,double to,double direction,bool nearest) {
   double forward=((to-from)%360+360)%360, backward=forward-360;
   Func<double,double> off=delegate(double sweep) { double mid=from+sweep/2, diff=((mid-direction)%360+540)%360-180; return Math.Abs(diff); };
   bool pickForward=nearest?off(forward)<=off(backward):off(forward)>=off(backward);
   return (float)(pickForward?forward:backward);
  }
  // Follow Windows: a circle half filled; light: a sun; dark: a crescent moon.
  void DrawIcon(Graphics g,int which,RectangleF box,Color ink) {
   float cx=box.X+box.Width/2, cy=box.Y+box.Height/2, r=box.Width/2;
   using(var brush=new SolidBrush(ink)) using(var pen=new Pen(ink,Math.Max(1.4f,1.5f*F)) { StartCap=LineCap.Round,EndCap=LineCap.Round }) {
    if(which==0) { g.DrawEllipse(pen,cx-r+1,cy-r+1,2*r-2,2*r-2); g.FillPie(brush,cx-r+1,cy-r+1,2*r-2,2*r-2,90,180); }
    else if(which==1) {
     float core=r*0.42f; g.FillEllipse(brush,cx-core,cy-core,2*core,2*core);
     for(int k=0;k<8;k++) { double a=k*Math.PI/4; g.DrawLine(pen,cx+(float)Math.Cos(a)*r*0.68f,cy+(float)Math.Sin(a)*r*0.68f,cx+(float)Math.Cos(a)*r*0.98f,cy+(float)Math.Sin(a)*r*0.98f); }
    } else {
     using(var moon=Crescent(cx,cy,r*0.85f,cx+r*0.45f,cy-r*0.35f,r*0.8f)) g.FillPath(brush,moon);
    }
   }
  }
 }
 // The language picker under the language button, in the theme picker's style: a large title and one card per
 // language with its round flag and its own name; the language in use is outlined in the accent color.
 sealed class LanguagePicker : Control {
  internal Color Surface=Color.White,Ink=Color.Black,Muted=Color.Gray,Edge=Color.Silver,Accent=Color.RoyalBlue;
  internal event Action<string> Picked;
  internal string Code="tr";
  int hover=-1;
  public LanguagePicker() {
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
   Cursor=Cursors.Hand; AccessibleRole=AccessibleRole.Grouping; AccessibleName=L.T("Dil");
  }
  float F { get { return Math.Max(1f,DeviceDpi/96f); } }
  int S(float px) { return (int)Math.Round(px*F); }
  internal Size Preferred { get { return new Size(S(300),S(168)); } }
  Rectangle Card(int i) { int pad=S(14), gap=S(8), w=(Width-pad*2-gap*2)/3; return new Rectangle(pad+i*(w+gap),S(60),w,S(92)); }
  int HitTest(Point p) { for(int i=0;i<L.Codes.Length;i++) if(Card(i).Contains(p)) return i; return -1; }
  protected override void OnMouseMove(MouseEventArgs e) { int h=HitTest(e.Location); if(h!=hover) { hover=h; Invalidate(); } }
  protected override void OnMouseLeave(EventArgs e) { hover=-1; Invalidate(); base.OnMouseLeave(e); }
  protected override void OnMouseUp(MouseEventArgs e) {
   base.OnMouseUp(e); if(e.Button!=MouseButtons.Left) return;
   int h=HitTest(e.Location); if(h<0 || L.Codes[h]==Code) return;
   if(Picked!=null) Picked(L.Codes[h]);
  }
  protected override void OnPaint(PaintEventArgs e) {
   var g=e.Graphics; g.Clear(Surface); g.SmoothingMode=SmoothingMode.AntiAlias; g.PixelOffsetMode=PixelOffsetMode.HighQuality;
   TextRenderer.DrawText(g,L.T("Dil"),Fonts.Get(Fonts.Ui.Name,16f,FontStyle.Bold),new Rectangle(0,S(12),Width,S(40)),Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
   var name=Fonts.Get(Fonts.Ui.Name,9.5f);
   for(int i=0;i<L.Codes.Length;i++) {
    var card=Card(i); bool chosen=L.Codes[i]==Code, hot=hover==i && !chosen;
    using(var path=ThemePicker.Round(card,S(12))) {
     using(var brush=new SolidBrush(chosen?Motion.Mix(Surface,Accent,0.14f):hot?Motion.Mix(Surface,Ink,0.08f):Motion.Mix(Surface,Ink,0.04f))) g.FillPath(brush,path);
     using(var pen=new Pen(chosen?Accent:Motion.Mix(Surface,Ink,0.12f),chosen?S(2):1f)) g.DrawPath(pen,path);
    }
    float flag=S(34);
    L.DrawFlag(g,new RectangleF(card.X+(card.Width-flag)/2f,card.Y+S(14),flag,flag),L.Codes[i]);
    TextRenderer.DrawText(g,L.Names[i],name,new Rectangle(card.X,card.Y+S(56),card.Width,S(24)),chosen?Ink:Motion.Mix(Muted,Ink,0.4f),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
   }
  }
 }
 // Where GoodbyeDPI works, in one row like the access card: the title, then a pill switch. The left half is
 // the blocked sites only (recommended), the right half every site; the accent knob slides under the chosen half.
 // The site list button sits next to it in the main window.
 sealed class SiteModeCard : Control {
  internal Color Surface=Color.White,Ink=Color.Black,Muted=Color.Gray,Edge=Color.Silver,Accent=Color.RoyalBlue;
  internal event Action<bool> Picked;
  bool sitesOnly; int hover=-1; // 0 blocked sites (left), 1 every site (right)
  readonly Tween slide;
  readonly ToolTip tip=new ToolTip { InitialDelay=300 };
  internal bool SitesOnly { get { return sitesOnly; } set { if(value==sitesOnly) return; sitesOnly=value; slide.To(value?1:0,260); Invalidate(); } }
  public SiteModeCard() {
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.SupportsTransparentBackColor,true);
   slide=new Tween(this,0); AccessibleRole=AccessibleRole.Grouping; AccessibleName=L.T("Çalışma alanı");
  }
  float F { get { return Math.Max(1f,DeviceDpi/96f); } }
  int S(float px) { return (int)Math.Round(px*F); }
  internal static Font TitleFont { get { return Fonts.Get(Fonts.Semibold.Name,12f); } }
  Rectangle Pill(Graphics g) { int x=TextRenderer.MeasureText(g,L.T("Çalışma alanı"),TitleFont,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix).Width+S(18); int w=Math.Max(S(120),Math.Min(S(400),Width-x-1)); return new Rectangle(x,0,w,Height-1); }
  Rectangle Half(Graphics g,int i) { var pill=Pill(g); int w=pill.Width/2; return new Rectangle(pill.X+i*w,pill.Y,i==0?w:pill.Width-w,pill.Height); }
  int HitTest(Point p) {
   using(var g=CreateGraphics()) {
    for(int i=0;i<2;i++) if(Half(g,i).Contains(p)) return i;
   }
   return -1;
  }
  protected override void OnMouseMove(MouseEventArgs e) {
   int h=HitTest(e.Location); if(h==hover) return; hover=h; Cursor=h>=0 && Enabled?Cursors.Hand:Cursors.Default; Invalidate();
   tip.SetToolTip(this,h==0?L.T("Önerilen, çünkü GoodbyeDPI yalnızca engelli sitelere karışır:\n• Diğer siteler yavaşlamaz, hız kaybı olmaz.\n• Devlet ve banka siteleri sorunsuz açılır."):null);
  }
  protected override void OnMouseLeave(EventArgs e) { hover=-1; Invalidate(); base.OnMouseLeave(e); }
  protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
  protected override void OnMouseUp(MouseEventArgs e) {
   base.OnMouseUp(e); if(e.Button!=MouseButtons.Left) return;
   int h=HitTest(e.Location);
   if(h<0 || !Enabled || (h==0)==sitesOnly) return;
   SitesOnly=h==0; if(Picked!=null) Picked(sitesOnly);
  }
  protected override void Dispose(bool disposing) { if(disposing) tip.Dispose(); base.Dispose(disposing); }
  protected override void OnPaint(PaintEventArgs e) {
   var g=e.Graphics; g.Clear(Surface); g.SmoothingMode=SmoothingMode.AntiAlias;
   TextRenderer.DrawText(g,L.T("Çalışma alanı"),TitleFont,new Rectangle(0,0,Width,Height),Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
   // The "?" in a small ring next to the title, for a page explaining the choice.
   // The pill: a soft track and the accent knob, which slides to the chosen half.
   float on=slide.Value; var pill=Pill(g);
   using(var path=ThemePicker.Round(pill,pill.Height/2)) using(var brush=new SolidBrush(Motion.Mix(Surface,Ink,0.07f))) g.FillPath(brush,path);
   int pad=S(3); var left=Half(g,0); var right=Half(g,1);
   float knobX=left.X+pad+(right.X-left.X)*(1-on), knobW=left.Width-2*pad+(right.Width-left.Width)*(1-on);
   var knob=new Rectangle((int)Math.Round(knobX),pill.Y+pad,(int)Math.Round(knobW),pill.Height-2*pad);
   using(var path=ThemePicker.Round(knob,knob.Height/2)) using(var brush=new SolidBrush(Enabled?Accent:Motion.Mix(Surface,Accent,0.45f))) g.FillPath(brush,path);
   string[] labels={L.T("Engelli siteler"),L.T("Tüm siteler")};
   var font=Fonts.Get(Fonts.Semibold.Name,10f); var glyphs=Fonts.Get(SoftButton.IconFamily,10.5f); string[] icons={"\uEA18","\uE774"};
   for(int i=0;i<2;i++) {
    var half=Half(g,i); float chosen=i==0?on:1-on; bool hot=hover==i && chosen<0.5f && Enabled;
    // The side not chosen stays faint until the pointer is on it.
    Color rest=Motion.Mix(Surface,Ink,!Enabled?0.35f:hot?0.85f:0.5f);
    Color ink=Motion.Mix(rest,AppPalette.AccentInk,chosen);
    // The left side carries a quiet "(önerilen)" after its name.
    string extra=i==0?" "+L.T("(önerilen)"):""; var extraFont=Fonts.Get(Fonts.Ui.Name,9f);
    int textWidth=TextRenderer.MeasureText(g,labels[i],font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix).Width, icon=S(16), gap=S(8);
    int extraWidth=extra.Length==0?0:TextRenderer.MeasureText(g,extra,extraFont,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix).Width+S(3);
    // Longer translations: first the "(recommended)" goes, then the name is cut, so nothing runs into the other half.
    int room=half.Width-S(6); if(icon+gap+textWidth+extraWidth>room) extraWidth=0;
    if(icon+gap+textWidth>room) textWidth=Math.Max(0,room-icon-gap);
    int x=half.X+(half.Width-icon-gap-textWidth-extraWidth)/2;
    if(extraWidth>0) TextRenderer.DrawText(g,extra,extraFont,new Rectangle(x+icon+gap+textWidth+S(3),half.Y,extraWidth,half.Height),Motion.Mix(chosen>0.5f?Accent:Surface,ink,0.8f),TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
    TextRenderer.DrawText(g,icons[i],glyphs,new Rectangle(x,half.Y,icon,half.Height),ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
    TextRenderer.DrawText(g,labels[i],font,new Rectangle(x+icon+gap,half.Y,textWidth+S(2),half.Height),ink,TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
   }
  }
 }
 static class WindowsIntegration {
  const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run", ApprovedKey=@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", TrayValue="GoodbyeDPITray";
  // Task Manager and Settings record a disabled startup entry under StartupApproved; it outlives the Run value, so the Run value alone does not mean Windows will start the tray.
  internal static bool TrayStartupEnabled() {
   using(var run=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey)) if(run==null || run.GetValue(TrayValue)==null) return false;
   using(var approved=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ApprovedKey)) { var state=approved==null?null:approved.GetValue(TrayValue) as byte[]; return state==null || state.Length==0 || (state[0]&1)==0; }
  }
  // Turning startup off keeps the Run entry and marks it disabled the same way Task Manager does, so both show the same state.
  internal static void SetTrayStartup(bool enabled) {
   using(var run=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey)) run.SetValue(TrayValue,"\""+System.IO.Path.Combine(Program.InstallDir,"GoodbyeDPI.Tray.exe")+"\" --tray");
   using(var approved=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(ApprovedKey)) {
    if(enabled) approved.DeleteValue(TrayValue,false);
    else { var state=new byte[12]; state[0]=3; BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(state,4); approved.SetValue(TrayValue,state,Microsoft.Win32.RegistryValueKind.Binary); }
   }
  }
  internal static void RemoveTrayStartup() {
   using(var run=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey,true)) if(run!=null) run.DeleteValue(TrayValue,false);
   using(var approved=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ApprovedKey,true)) if(approved!=null) approved.DeleteValue(TrayValue,false);
  }
  [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
  [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out int value,int size);
  internal static int LastCaptionResult;
  internal static string ShellStatus=L.T("Henüz oluşturulmadı");
  internal static void ThemeCaption(Form form,bool dark,Color background,Color foreground) {
   // A form shown as a page inside the main window has no title bar of its own.
   if(!form.IsHandleCreated || !form.TopLevel) return;
   try {
    int mode=dark && !SystemInformation.HighContrast?1:0;
    int corners=2; DwmSetWindowAttribute(form.Handle,33,ref corners,4);
    LastCaptionResult=DwmSetWindowAttribute(form.Handle,20,ref mode,4);
    // Color attributes are supported on Windows 11. Older Windows returns
    // E_INVALIDARG; keep its native frame rather than replace the title bar.
    int caption=SystemInformation.HighContrast?-1:ColorTranslator.ToWin32(background);
    int text=SystemInformation.HighContrast?-1:ColorTranslator.ToWin32(foreground);
    int border=-1;
    DwmSetWindowAttribute(form.Handle,35,ref caption,4);
    DwmSetWindowAttribute(form.Handle,36,ref text,4);
    DwmSetWindowAttribute(form.Handle,34,ref border,4);
   } catch(DllNotFoundException) { LastCaptionResult=-1; } catch(EntryPointNotFoundException) { LastCaptionResult=-1; }
  }
  internal static readonly string[] Actions={"show","start","stop","restart","profiles","settings","exit"};
  // The jump list keeps only the tasks that do something without opening the window; each has its own icon.
  internal static readonly string[] JumpActions={"start","stop","restart"};
  internal static string[] JumpTitles { get { return new string[]{L.T("GoodbyeDPI'ı başlat"),L.T("GoodbyeDPI'ı durdur"),L.T("GoodbyeDPI'ı yeniden başlat")}; } }
  internal static JumpList BuildJumpList(string executable) {
   var list=new JumpList(); list.ShowRecentCategory=false; list.ShowFrequentCategory=false;
   for(int i=0;i<JumpActions.Length;i++) {
    string icon=JumpIcons.PathFor(JumpActions[i]);
    list.JumpItems.Add(new JumpTask { Title=JumpTitles[i],Description=JumpTitles[i],ApplicationPath=executable,Arguments="--action "+JumpActions[i],WorkingDirectory=System.IO.Path.GetDirectoryName(executable),IconResourcePath=icon ?? executable,IconResourceIndex=0 });
   }
   return list;
  }
  internal static void RegisterJumpList() {
   try {
    var list=BuildJumpList(Application.ExecutablePath);
    int rejected=0; list.JumpItemsRejected+=delegate(object sender,JumpItemsRejectedEventArgs e) { rejected+=e.RejectedItems.Count; };
    list.Apply(); ShellStatus=rejected==0?L.T("Görevler kaydedildi"):rejected+L.T(" görev Windows tarafından reddedildi");
   } catch(Exception ex) { ShellStatus=L.T("Kullanılamıyor: ")+ex.Message; AppInfo.Log("Jump List: "+ex.Message); }
  }
 }
 // Round icons for the jump list tasks: green play, red stop, blue restart arrow. The shell wants a file,
 // so they are drawn once into the user's app data folder (the uninstall removes that folder).
 static class JumpIcons {
  internal static string Folder { get { return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(AppInfo.LogPath)),"Icons"); } }
  // Bump the suffix when the drawing changes, so Windows does not keep showing its cached copy.
  internal static string PathFor(string action) {
   try {
    string path=System.IO.Path.Combine(Folder,action+"-2.ico");
    if(!System.IO.File.Exists(path)) { System.IO.Directory.CreateDirectory(Folder); System.IO.File.WriteAllBytes(path,Icon(action)); }
    return path;
   } catch(Exception ex) { AppInfo.Log("Jump List simgesi: "+ex.Message); return null; }
  }
  internal static byte[] Icon(string action) {
   int[] sizes={16,20,24,32,48,64};
   var images=new byte[sizes.Length][];
   for(int i=0;i<sizes.Length;i++) using(var bitmap=Draw(action,sizes[i])) images[i]=Dib(bitmap);
   // Classic ICO container with 32-bit images, readable by every part of Windows.
   using(var stream=new System.IO.MemoryStream()) using(var writer=new System.IO.BinaryWriter(stream)) {
    writer.Write((short)0); writer.Write((short)1); writer.Write((short)sizes.Length);
    int offset=6+16*sizes.Length;
    for(int i=0;i<sizes.Length;i++) { writer.Write((byte)sizes[i]); writer.Write((byte)sizes[i]); writer.Write((byte)0); writer.Write((byte)0); writer.Write((short)1); writer.Write((short)32); writer.Write(images[i].Length); writer.Write(offset); offset+=images[i].Length; }
    foreach(byte[] image in images) writer.Write(image);
    writer.Flush(); return stream.ToArray();
   }
  }
  // Icon image: BITMAPINFOHEADER (height doubled for the mask), bottom-up BGRA pixels, then an empty AND mask.
  static byte[] Dib(Bitmap bitmap) {
   int size=bitmap.Width, maskStride=((size+31)/32)*4;
   using(var stream=new System.IO.MemoryStream()) using(var writer=new System.IO.BinaryWriter(stream)) {
    writer.Write(40); writer.Write(size); writer.Write(size*2); writer.Write((short)1); writer.Write((short)32); writer.Write(0); writer.Write(size*size*4+maskStride*size); writer.Write(0); writer.Write(0); writer.Write(0); writer.Write(0);
    for(int y=size-1;y>=0;y--) for(int x=0;x<size;x++) { Color c=bitmap.GetPixel(x,y); writer.Write(c.B); writer.Write(c.G); writer.Write(c.R); writer.Write(c.A); }
    writer.Write(new byte[maskStride*size]);
    writer.Flush(); return stream.ToArray();
   }
  }
  static Bitmap Draw(string action,int size) {
   var bitmap=new Bitmap(size,size,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
   using(var g=Graphics.FromImage(bitmap)) {
    g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
    Color fill=action=="start"?Color.FromArgb(0x16,0xA3,0x4A):action=="stop"?Color.FromArgb(0xDC,0x26,0x26):Color.FromArgb(0x25,0x63,0xEB);
    float s=size;
    using(var brush=new SolidBrush(fill)) g.FillEllipse(brush,0.5f,0.5f,s-1,s-1);
    using(var white=new SolidBrush(Color.White)) {
     if(action=="start") g.FillPolygon(white,new[]{new PointF(s*0.40f,s*0.29f),new PointF(s*0.40f,s*0.71f),new PointF(s*0.74f,s*0.5f)});
     else if(action=="stop") using(var square=SoftButton.Round(Rectangle.Round(new RectangleF(s*0.31f,s*0.31f,s*0.38f,s*0.38f)),Math.Max(2,size/8))) g.FillPath(white,square);
     else {
      using(var pen=new Pen(Color.White,Math.Max(1.6f,s*0.11f))) { pen.StartCap=System.Drawing.Drawing2D.LineCap.Round; g.DrawArc(pen,s*0.27f,s*0.27f,s*0.46f,s*0.46f,-60,290); }
      // Arrow head at the open end of the arc.
      double angle=-60*Math.PI/180; float cx=s*0.5f+(float)Math.Cos(angle)*s*0.23f, cy=s*0.5f+(float)Math.Sin(angle)*s*0.23f, h=s*0.17f;
      g.FillPolygon(white,new[]{new PointF(cx-h*0.2f,cy-h),new PointF(cx+h*0.95f,cy+h*0.05f),new PointF(cx-h*0.45f,cy+h*0.7f)});
     }
    }
   }
   return bitmap;
  }
 }
 // One shared renderer keeps the menus consistent. The tray menus keep the classic look; the menus that open from
 // the main window (Modern) share one design: Windows 11's rounded window, a soft fill under the mouse, the chosen
 // item marked by an accent check on the right, icons in one column on the left and descriptions as a muted line.
 class MenuRenderer : ToolStripProfessionalRenderer {
  readonly Color background,foreground,selection,accent,border,muted,hover;
  // Rounded corners for the window of the menu (the drop-down pickers); the tray menus stay square.
  internal bool Rounded;
  // The main window's menus: no check or image column, everything laid out by this renderer.
  internal bool Modern;
  bool systemCorners;
  [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
  protected override void Initialize(ToolStrip toolStrip) {
   base.Initialize(toolStrip);
   Motion.FadeMenu(toolStrip as ToolStripDropDown);
   if(!Rounded) return;
   toolStrip.SizeChanged+=delegate { Shape(toolStrip); };
   // Windows 11 rounds the menu window itself, with a smooth edge and its own border; older Windows clips a region.
   if(toolStrip.IsHandleCreated) RoundWindow(toolStrip); else toolStrip.HandleCreated+=delegate { RoundWindow(toolStrip); };
  }
  void RoundWindow(ToolStrip strip) {
   try {
    int corner=3; systemCorners=DwmSetWindowAttribute(strip.Handle,33,ref corner,4)==0; // DWMWA_WINDOW_CORNER_PREFERENCE: small round
    if(systemCorners) { int edge=ColorTranslator.ToWin32(border); DwmSetWindowAttribute(strip.Handle,34,ref edge,4); strip.Region=null; } // DWMWA_BORDER_COLOR
   } catch(DllNotFoundException) { systemCorners=false; } catch(EntryPointNotFoundException) { systemCorners=false; }
  }
  void Shape(ToolStrip strip) { if(systemCorners || strip.Width<20 || strip.Height<20) return; using(var path=SoftButton.Round(new Rectangle(0,0,strip.Width,strip.Height),16)) strip.Region=new Region(path); }
  internal MenuRenderer(Color bg,Color fg,Color selected) {
   background=bg; foreground=fg; bool dark=bg.GetBrightness()<0.5f;
   selection=SystemInformation.HighContrast?SystemColors.Highlight:AppPalette.Selection(dark);
   accent=SystemInformation.HighContrast?SystemColors.HighlightText:dark?AppPalette.Mint:AppPalette.Accent;
   border=SystemInformation.HighContrast?SystemColors.WindowText:AppPalette.Border(dark);
   muted=SystemInformation.HighContrast?fg:Blend(fg,bg,0.6f);
   hover=SystemInformation.HighContrast?SystemColors.Highlight:Blend(fg,bg,dark?0.09f:0.06f);
   RoundedEdges=false;
  }
  protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(background); }
  protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { using(var brush=new SolidBrush(background)) e.Graphics.FillRectangle(brush,e.AffectedBounds); }
  protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) {
   if(Rounded && systemCorners) return;
   if(Rounded) { Shape(e.ToolStrip); e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias; using(var path=SoftButton.Round(new Rectangle(0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1),16)) using(var pen=new Pen(border)) e.Graphics.DrawPath(pen,path); return; }
   using(var pen=new Pen(border)) e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
  }
  protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) {
   var item=e.Item as ToolStripMenuItem;
   if(Modern) {
    // Only the row under the mouse (or keyboard focus) gets a fill; the chosen row shows its check instead.
    if(!e.Item.Enabled || !e.Item.Selected) return;
    e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    using(var path=SoftButton.Round(new Rectangle(2,1,e.Item.Width-4,e.Item.Height-2),12)) using(var brush=new SolidBrush(hover)) e.Graphics.FillPath(brush,path);
    return;
   }
   bool active=(e.Item.Enabled && e.Item.Selected) || (item!=null && item.Checked); if(active) { e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias; using(var path=SoftButton.Round(new Rectangle(3,1,e.Item.Width-6,e.Item.Height-2),10)) using(var brush=new SolidBrush(selection)) e.Graphics.FillPath(brush,path); }
  }
  protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { if(Modern) return; e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias; var r=e.ImageRectangle; using(var pen=new Pen(accent,2)) e.Graphics.DrawLines(pen,new[]{new Point(r.Left+3,r.Top+r.Height/2),new Point(r.Left+7,r.Top+r.Height/2+4),new Point(r.Right-2,r.Top+3)}); }
  protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e) { if(!Modern) base.OnRenderItemImage(e); }
  protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor=!e.Item.Enabled?SystemColors.GrayText:SystemInformation.HighContrast && e.Item.Selected?SystemColors.HighlightText:foreground; base.OnRenderArrow(e); }
  protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) { int inset=Modern?8:12; using(var pen=new Pen(border)) e.Graphics.DrawLine(pen,inset,e.Item.Height/2,e.Item.Width-inset,e.Item.Height/2); }
  // Sizes in the drawing code are written at 100 %; the menu's own screen scale grows them with the text.
  protected static int Px(ToolStrip strip,int px) { return (int)Math.Round(px*Math.Max(1f,strip.DeviceDpi/96f)); }
  // Draws a row of a Modern menu: icon column, name, optional muted description, and the check on the right.
  protected void DrawModernRow(ToolStripItemTextRenderEventArgs e,Action<Graphics,Rectangle,Color> icon) {
   Func<int,int> s=delegate(int px) { return Px(e.ToolStrip,px); };
   var g=e.Graphics; var item=e.Item as ToolStripMenuItem; g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   bool selected=e.Item.Selected && e.Item.Enabled, chosen=item!=null && item.Checked, find=Convert.ToString(e.Item.Tag)=="accent";
   Color ink=!e.Item.Enabled?Blend(foreground,background,0.45f):SystemInformation.HighContrast && selected?SystemColors.HighlightText:find?accent:foreground;
   string hint=e.Item.AccessibleDescription; bool twoLines=!String.IsNullOrEmpty(hint) && e.Item.Height>=s(50);
   int width=Math.Min(e.Item.Width,e.ToolStrip.ClientSize.Width), x=s(12), top=twoLines?s(8):0, line=twoLines?s(22):e.Item.Height;
   var iconBox=new Rectangle(x,top+(line-s(18))/2,s(18),s(18));
   bool hasIcon=icon!=null || e.Item.Image!=null || find;
   if(icon!=null) icon(g,iconBox,ink);
   else if(e.Item.Image!=null) { g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(e.Item.Image,iconBox); }
   else if(find) using(var pen=new Pen(ink,1.7f) { StartCap=System.Drawing.Drawing2D.LineCap.Round,EndCap=System.Drawing.Drawing2D.LineCap.Round }) { g.DrawEllipse(pen,iconBox.X+1,iconBox.Y+1,s(11),s(11)); g.DrawLine(pen,iconBox.X+s(11),iconBox.Y+s(11),iconBox.Right-1,iconBox.Bottom-1); }
   int textX=x+s(hasIcon?30:4), checkSpace=s(28), textWidth=Math.Max(1,width-textX-checkSpace);
   var font=chosen || find?Fonts.Get(e.TextFont,FontStyle.Bold):e.TextFont;
   TextRenderer.DrawText(g,e.Text,font,new Rectangle(textX,top,textWidth,line),ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
   if(twoLines) TextRenderer.DrawText(g,hint,Fonts.Get(e.TextFont.FontFamily,8.5f),new Rectangle(textX,top+line,textWidth+checkSpace-s(8),e.Item.Height-top-line-s(4)),SystemInformation.HighContrast && selected?SystemColors.HighlightText:muted,TextFormatFlags.Left|TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
   if(chosen) { float cx=width-s(22), cy=top+line/2, u=s(100)/100f; using(var pen=new Pen(SystemInformation.HighContrast && selected?SystemColors.HighlightText:accent,2f) { StartCap=System.Drawing.Drawing2D.LineCap.Round,EndCap=System.Drawing.Drawing2D.LineCap.Round,LineJoin=System.Drawing.Drawing2D.LineJoin.Round }) g.DrawLines(pen,new[]{new PointF(cx-5*u,cy),new PointF(cx-1.5f*u,cy+3.5f*u),new PointF(cx+5*u,cy-4*u)}); }
  }
  protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
   if(Modern && e.Item is ToolStripMenuItem) { DrawModernRow(e,null); return; }
   var item=e.Item as ToolStripMenuItem; e.TextColor=!e.Item.Enabled?SystemColors.GrayText:SystemInformation.HighContrast && e.Item.Selected?SystemColors.HighlightText:item!=null && (item.Checked || Convert.ToString(item.Tag)=="accent")?accent:foreground;
   // An item with a description (AccessibleDescription) shows it as a smaller, muted second line under its name.
   string hint=e.Item.AccessibleDescription;
   if(String.IsNullOrEmpty(hint) || e.Item.Height<52) { base.OnRenderItemText(e); return; }
   int x=e.TextRectangle.X, width=Math.Min(e.Item.Width,e.ToolStrip.ClientSize.Width)-x-14;
   TextRenderer.DrawText(e.Graphics,e.Text,e.TextFont,new Rectangle(x,8,width,22),e.TextColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
   { var small=Fonts.Get(e.TextFont.FontFamily,8.5f); TextRenderer.DrawText(e.Graphics,hint,small,new Rectangle(x,30,width,e.Item.Height-34),Blend(foreground,background,0.62f),TextFormatFlags.Left|TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix); }
  }
  internal static Color Blend(Color a,Color b,float share) { return Color.FromArgb((int)(a.R*share+b.R*(1-share)),(int)(a.G*share+b.G*(1-share)),(int)(a.B*share+b.B*(1-share))); }
  // The tray menu and its submenus in the same look, with tighter rows (32 px) since it lists more commands.
  // A width of 0 fits the menu to its longest item, so a short menu has no empty band on the right.
  internal static void PrepareTree(ToolStripDropDownMenu menu,Color surface,Color ink,Color border,int width) {
   // Sizes are written at 100 %; the menu's own screen scale grows them with the text.
   float f=menu.DeviceDpi/96f; Func<int,int> s=delegate(int px) { return (int)Math.Round(px*f); };
   if(width<=0) {
    int widest=0; var font=Fonts.Get(Fonts.Ui.Name,10f);
    foreach(ToolStripItem item in menu.Items) if(item is ToolStripMenuItem) widest=Math.Max(widest,TextRenderer.MeasureText(item.Text,font).Width+(((ToolStripMenuItem)item).HasDropDownItems?s(20):0));
    // Row text starts 16 px in; 28 px on the right keep room for a check mark, 8 px is the menu's own padding.
    width=Math.Max(s(150),widest+s(16+28+8));
   } else width=s(width);
   menu.ShowCheckMargin=false; menu.ShowImageMargin=false; menu.Padding=new Padding(4); menu.DropShadowEnabled=true;
   menu.BackColor=surface; menu.ForeColor=ink; menu.Font=Fonts.Get(Fonts.Ui.Name,10f); menu.MinimumSize=new Size(width,0);
   menu.Renderer=new MenuRenderer(surface,ink,border) { Rounded=true,Modern=true };
   foreach(ToolStripItem item in menu.Items) {
    item.AutoSize=false; item.Margin=Padding.Empty; item.BackColor=surface; item.ForeColor=ink; item.Font=Fonts.Get(Fonts.Ui.Name,10f);
    if(item is ToolStripSeparator) { item.Size=new Size(width-s(8),s(9)); continue; }
    int height=s(32);
    if(!String.IsNullOrEmpty(item.AccessibleDescription)) height=Math.Max(s(60),s(8+22)+TextRenderer.MeasureText(item.AccessibleDescription,Fonts.Get(Fonts.Ui.Name,8.5f),new Size(Math.Max(40,width-s(8+16+20)),Int32.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+s(8));
    item.Size=new Size(width-s(8),height);
    var parent=item as ToolStripMenuItem;
    if(parent!=null && parent.HasDropDownItems) { var sub=parent.DropDown as ToolStripDropDownMenu; if(sub!=null) PrepareTree(sub,surface,ink,border,0); }
   }
  }
  // Sets up a main-window menu for the Modern look: one padding, one font, roomy rows, no check or image column.
  internal static void Prepare(ToolStripDropDownMenu menu,Color surface,Color ink,Color border,int width) {
   float f=menu.DeviceDpi/96f; Func<int,int> s=delegate(int px) { return (int)Math.Round(px*f); }; width=Math.Max(width,s(width));
   menu.ShowCheckMargin=false; menu.ShowImageMargin=false; menu.Padding=new Padding(5); menu.DropShadowEnabled=true;
   menu.BackColor=surface; menu.ForeColor=ink; menu.MinimumSize=new Size(width,0);
   menu.Renderer=new MenuRenderer(surface,ink,border) { Rounded=true,Modern=true };
   foreach(ToolStripItem item in menu.Items) {
    item.AutoSize=false; item.Margin=Padding.Empty; item.BackColor=surface; item.ForeColor=ink;
    if(item is ToolStripSeparator) { item.Size=new Size(width-s(10),s(11)); continue; }
    if(item is ToolStripMenuItem) item.Font=Fonts.Get(Fonts.Ui.Name,10f,Convert.ToString(item.Tag)=="accent"?FontStyle.Bold:FontStyle.Regular);
    bool described=!String.IsNullOrEmpty(item.AccessibleDescription) && !(item is ToolStripLabel);
    if(item is ToolStripLabel) continue;
    // A description wraps to as many lines as it needs under the name.
    int height=s(36);
    if(described) { bool icon=item.Image!=null || Convert.ToString(item.Tag)=="accent"; int textWidth=Math.Max(40,width-s(10+(icon?42:16)+20)); height=s(8+22)+TextRenderer.MeasureText(item.AccessibleDescription,Fonts.Get(Fonts.Ui.Name,8.5f),new Size(textWidth,Int32.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+s(8); }
    item.Size=new Size(width-s(10),height);
   }
  }
 }
}
