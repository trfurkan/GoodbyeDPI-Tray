// What the app asks of Windows, answered by Linux: the service (systemd, through the gdpi command), the settings, the
// notifications, the single running copy. Copyright 2026 Furkan (trfurkan), Apache License 2.0.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using SkiaSharp;

namespace GoodbyeTray {
 static class Linux {
  internal const string Unit="goodbyedpi-tray.service", PhoneHelp="https://github.com/trfurkan/GoodbyeDPI-Tray/blob/main/linux/README.md";
  internal static string Etc=Environment.GetEnvironmentVariable("GDPI_ETC") ?? "/etc/goodbyedpi-tray", BreakFile=Environment.GetEnvironmentVariable("GDPI_BREAK") ?? "/run/goodbyedpi-tray-break";
  internal static string Config=>Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is string x && x.StartsWith('/')?x:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".config"),"goodbyedpi-tray");
  internal static string Runtime { get { string dir=Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"); return String.IsNullOrEmpty(dir)?Path.GetTempPath():dir; } }
  internal static (int Code,string Output,string Error) Run(string file,params string[] arguments) {
   var start=new ProcessStartInfo(file) { UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true }; foreach(string a in arguments) start.ArgumentList.Add(a);
   // Messages of the command are shown in the app's language.
   start.Environment["LC_ALL"]=L.Current=="tr"?"tr_TR.UTF-8":"C.UTF-8";
   try { using var p=Process.Start(start); p.StandardInput.Close(); var error=p.StandardError.ReadToEndAsync(); string output=p.StandardOutput.ReadToEnd(); p.WaitForExit(); return (p.ExitCode,output,error.Result); }
   catch(System.ComponentModel.Win32Exception ex) { return (127,"",ex.Message); }
  }
  // Changes go through one small command that polkit lets the signed-in user run without a password, as the installer does
  // on Windows; opening the engine to other devices is not among them and asks for one.
  internal static void Control(params string[] arguments) {
   bool open=arguments[0]=="phone"; var all=new List<string> { open?"/usr/bin/gdpi":"/usr/lib/goodbyedpi-tray/control" }; all.AddRange(arguments);
   var r=Run("pkexec",all.ToArray()); lock(stateLock) stateAt=0; lock(consoleLock) consoleAt=0;
   if(r.Code==126) throw new System.ComponentModel.Win32Exception(1223);
   if(r.Code!=0) { string why=(r.Error.Trim().Length>0?r.Error:r.Output).Trim(); throw new InvalidOperationException(why.Length>0?why:L.T("İşlem tamamlanamadı")); }
  }
  // ---- state: one question to systemd answers everything asked within a moment ----
  static readonly object stateLock=new(); static long stateAt; static Dictionary<string,string> state=new();
  static string State(string name) {
   lock(stateLock) {
    if(stateAt==0 || Environment.TickCount64-stateAt>300) {
     state=new(); foreach(string line in Run("systemctl","show",Unit,"-p","LoadState,ActiveState,SubState,UnitFileState,MainPID,InvocationID").Output.Split('\n')) { int cut=line.IndexOf('='); if(cut>0) state[line[..cut]]=line[(cut+1)..].Trim(); }
     stateAt=Math.Max(1,Environment.TickCount64);
    }
    return state.GetValueOrDefault(name,"");
   }
  }
  internal static bool Installed=>State("LoadState")=="loaded";
  internal static bool AtStartup=>State("UnitFileState")=="enabled";
  internal static ServiceControllerStatus Status() {
   if(BreakEnd()!=null) return ServiceControllerStatus.Running; // on a break the service counts as running, as on Windows
   return State("ActiveState") switch { "active"=>ServiceControllerStatus.Running,"activating" or "reloading"=>ServiceControllerStatus.StartPending,"deactivating"=>ServiceControllerStatus.StopPending,_=>ServiceControllerStatus.Stopped };
  }
  internal static bool IsRunning(int profile)=>Profile()==profile && BreakEnd()==null && State("ActiveState")=="active";
  internal static DateTime? BreakEnd() { try { return File.Exists(BreakFile) && Int64.TryParse(File.ReadAllText(BreakFile).Trim(),out long end)?DateTimeOffset.FromUnixTimeSeconds(end).UtcDateTime:null; } catch(Exception) { return null; } }
  // ---- settings ----
  internal static string Setting(string name,string other) { try { string value=File.ReadLines(Path.Combine(Etc,"settings")).LastOrDefault(l=>l.StartsWith(name+"=")); return value==null?other:value[(name.Length+1)..].Trim(); } catch(IOException) { return other; } catch(UnauthorizedAccessException) { return other; } }
  internal static string[] Lines(string file) { try { return File.ReadAllLines(Path.Combine(Etc,file)).Select(l=>l.Trim()).Where(l=>l.Length>0 && l[0]!='#').ToArray(); } catch(IOException) { return Array.Empty<string>(); } catch(UnauthorizedAccessException) { return Array.Empty<string>(); } }
  internal static int Profile() { return Int32.TryParse(Setting("profile","0"),out int p) && p>=0 && p<Program.ProfileCount?p:0; }
  internal static bool Phone=>Setting("share","off")=="on";
  // ---- the console: the engine's lines from the journal, in the form the console window reads ----
  static readonly object consoleLock=new(); static long consoleAt;
  internal static string ConsoleFile() {
   string path=Path.Combine(Runtime,"goodbyedpi-tray-console.log");
   lock(consoleLock) if(consoleAt==0 || Environment.TickCount64-consoleAt>250) {
    try {
     var end=BreakEnd(); var status=Status(); string pid=State("MainPID"); string frame;
     if(end!=null) frame=EngineConsole.Encode(Profile(),"paused",0,end.Value.Ticks.ToString());
     else frame=EngineConsole.Encode(Profile(),status==ServiceControllerStatus.Running?"running":status==ServiceControllerStatus.StartPending?"starting":"stopped",Int32.TryParse(pid,out int id)?id:0,Journal());
     string fresh=path+".new"; File.WriteAllText(fresh,frame); File.Move(fresh,path,true);
    } catch(Exception ex) { AppInfo.Log("Motor konsolu: "+ex.Message); }
    consoleAt=Math.Max(1,Environment.TickCount64);
   }
   return path;
  }
  static string Journal() { var r=Run("journalctl","-u",Unit,"-n","400","--no-pager","-o","short-iso","-q"); return String.Join(Environment.NewLine,r.Output.Split('\n').Select(Short)); }
  // "2026-12-15T21:04:05+0300 host goodbyedpi-engine[123]: ready" -> "21:04:05  ready"
  static string Short(string line) { int t=line.IndexOf('T'), colon=line.IndexOf("]: ",StringComparison.Ordinal); return t==10 && line.Length>19 && colon>0?line.Substring(11,8)+"  "+line[(colon+3)..]:line; }
  // ---- first start, texts ----
  internal static string Distribution() { try { string line=File.ReadLines("/etc/os-release").FirstOrDefault(l=>l.StartsWith("PRETTY_NAME=")); return (line==null?"Linux":line[12..].Trim('"'))+" · "+Environment.OSVersion.Version; } catch(Exception) { return Environment.OSVersion.VersionString; } }
  internal static void FirstStart() { if(Store.Get("TrayChosen")!=null) return; Store.Set("TrayChosen","1"); try { Autostart(true); } catch(Exception ex) { AppInfo.Log("Açılış kaydı: "+ex.Message); } }
  static string AutostartFile=>Path.Combine(Path.GetDirectoryName(Config),"autostart","goodbyedpi-tray.desktop");
  internal static bool AutostartOn=>File.Exists(AutostartFile);
  internal static void Autostart(bool on) {
   if(!on) { File.Delete(AutostartFile); return; }
   Directory.CreateDirectory(Path.GetDirectoryName(AutostartFile)); File.WriteAllText(AutostartFile,"[Desktop Entry]\nType=Application\nName=GoodbyeDPI Tray\nExec=goodbyedpi-tray --tray\nIcon=goodbyedpi-tray\nX-GNOME-Autostart-enabled=true\n");
  }
  internal static void Uninstall(Form owner) { AppMessage.Show(owner,L.T("Uygulamayı paket yöneticin kaldırır. Terminalde şunu çalıştır:")+"\n\nsudo pacman -Rns goodbyedpi-tray",L.T("Uygulamayı kaldır"),MessageBoxButtons.OK,MessageBoxIcon.Information); }
  // Releases without a Linux package are of no use here, so they are not announced.
  internal static string Release(string json) { string version=UpdateCheck.ReadRelease(json); return json.Contains("goodbyedpi-tray-",StringComparison.Ordinal) && json.Contains(".pkg.tar.",StringComparison.Ordinal)?version:null; }
  // ---- the phone (gdpi phone): the one thing the Windows app does not have ----
  internal static ToolStripMenuItem PhoneItem(MainForm form) {
   var item=new ToolStripMenuItem(L.T("Telefonunda da kullan…"),null,delegate { AskPhone(form); }); return item;
  }
  static async void AskPhone(MainForm form) {
   bool on=Phone; form.DispatchCommand("show");
   string text=on?L.T("Motor şu anda Tailscale cihazların için de çalışıyor. Kapatılsın mı?"):L.T("Telefonun, Tailscale üzerinden bu bilgisayarı kullanarak engelli siteleri açabilir. Modemde port açman gerekmez; yalnızca senin Tailscale cihazların bağlanabilir.\n\nAçılsın mı? Yönetici parolan sorulacak.");
   if(AppMessage.Show(form,text,L.T("Telefonunda da kullan"),MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) return;
   try {
    await Task.Run(()=>Control("phone",on?"off":"on"));
    AppMessage.Show(form,on?L.T("Kapatıldı. Motor yalnızca bu bilgisayarda çalışıyor."):L.T("Açıldı. Kalan adımlar:\n\n1. Terminalde: sudo tailscale set --advertise-exit-node\n2. login.tailscale.com/admin/machines sayfasında bu bilgisayar > Edit exit node > Use as exit node\n3. Telefonda Tailscale > Exit node > bu bilgisayar"),L.T("Telefonunda da kullan"),MessageBoxButtons.OK,MessageBoxIcon.Information);
   } catch(System.ComponentModel.Win32Exception) { } catch(Exception ex) { AppInfo.Log(ex.ToString()); AppMessage.Show(form,ex.Message,L.T("İşlem tamamlanamadı"),MessageBoxButtons.OK,MessageBoxIcon.Warning); }
  }
  internal static string AboutEngine=>L.T("Motor: GoodbyeDPI yöntemlerini kullanan kendi Linux motorumuz");
 }

 // Only the calls whose answer matters; build/adapt gives the rest an empty one.
 static class Native {
  internal static IntPtr SendMessage(IntPtr window,int message,IntPtr w,string text) { if(message==0x1501 && Control.FromHandle(window) is TextBox box) box.Cue=text; return IntPtr.Zero; } // EM_SETCUEBANNER
  static Color FromRef(int value)=>Color.FromArgb(value&255,value>>8&255,value>>16&255);
  internal static int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size) {
   if(Control.FromHandle(window) is not Form form) return -1; // menus round their own corners
   if(attribute==35) form.CaptionBack=value==-1?Color.Empty:FromRef(value); else if(attribute==36) form.CaptionInk=value==-1?Color.Empty:FromRef(value);
   form.Repaint(); return 0;
  }
  internal static bool IsZoomed(IntPtr window)=>Control.FromHandle(window) is Form f && f.WindowState==FormWindowState.Maximized;
 }
 static class NativeConsoleSession { internal static void FlushDns() { } } // gdpi does it whenever the engine starts or stops; from here the desktop would ask for a password

 // A picture held over a form: the form paints it above everything else in its place.
 class Overlay : Form {
  static readonly List<Overlay> all=new(); protected readonly Bitmap Frame; byte alpha; bool pushed;
  protected Overlay(Rectangle screen,bool topmost) { Frame=new Bitmap(screen.Width,screen.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb); Bounds=screen; all.Add(this); }
  internal override bool Windowless=>true;
  internal static IEnumerable<Overlay> Over(Form form)=>all.Where(o=>o.pushed && o.Bounds==new Rectangle(form.PointToScreen(Point.Empty),form.ClientSize));
  internal void Paint(SKCanvas canvas) { using var paint=new SKPaint { Color=new SKColor(255,255,255,alpha) }; canvas.DrawBitmap(Frame.Pixels,0,0,paint); }
  protected void Push(byte level) { alpha=level; pushed=true; Refreshed(); }
  void Refreshed() { foreach(var f in Open) if(f.RectangleToScreen(f.ClientRectangle)==Bounds) f.Dirty(); }
  internal static Bitmap Snapshot(Form owner) { var shot=new Bitmap(owner.ClientSize.Width,owner.ClientSize.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb); owner.DrawToBitmap(shot,owner.ClientRectangle); return shot; }
  internal static bool CanAnimate(Form owner) { return Motion.Enabled && !Application.Headless && owner.Visible && owner.IsHandleCreated && owner.WindowState!=FormWindowState.Minimized && owner.ClientSize.Width>0 && owner.ClientSize.Height>0; }
  protected override void Dispose(bool disposing) { if(disposing && all.Remove(this)) { Refreshed(); Frame.Dispose(); } base.Dispose(disposing); }
 }

 static class Toast {
  static readonly ConcurrentDictionary<Process,bool> waiting=new(); // notify-send stays until its notification is closed
  internal static void End() { foreach(var p in waiting.Keys) try { p.Kill(); } catch(Exception) { } }
  // The desktop's own notification; a click on it runs clicked. False when there is no notify-send.
  internal static bool Show(string title,string body,Control owner,Action clicked) {
   if(Application.Headless) return true;
   try {
    var start=new ProcessStartInfo("notify-send") { UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true }; foreach(string a in new[]{"--app-name=GoodbyeDPI Tray","--icon=goodbyedpi-tray","--action=default="+L.T("Aç"),title,body}) start.ArgumentList.Add(a);
    var p=Process.Start(start); waiting[p]=true; Task.Run(()=>{ using(p) { string answer=p.StandardOutput.ReadToEnd(); p.WaitForExit(); waiting.TryRemove(p,out _); if(answer.Trim()=="default" && clicked!=null) Avalonia.Threading.Dispatcher.UIThread.Post(clicked); } }); return true;
   } catch(Exception ex) { AppInfo.Log("Bildirim: "+ex.Message); return false; }
  }
 }

 // A second start hands its command to the copy already running, over a socket only this user can reach. It stays open as
 // long as the app runs: a window that replaces another (new language) goes on with the same one.
 sealed class AppCommands : IDisposable {
  static string Address=>Path.Combine(Linux.Runtime,"goodbyedpi-tray.sock"); static readonly ConcurrentQueue<string> waiting=new(); static Socket listener;
  internal static bool IsValid(string command)=>Array.IndexOf(WindowsIntegration.Actions,command)>=0;
  internal AppCommands() {
   if(Application.Headless || listener!=null) return;
   try { File.Delete(Address); listener=new Socket(AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified); listener.Bind(new UnixDomainSocketEndPoint(Address)); if(!OperatingSystem.IsWindows()) File.SetUnixFileMode(Address,UnixFileMode.UserRead|UnixFileMode.UserWrite); listener.Listen(4); _=Listen(); }
   catch(Exception ex) { AppInfo.Log("Komut kanalı: "+ex.Message); }
  }
  static async Task Listen() {
   var buffer=new byte[64];
   while(true) {
    try { using var client=await listener.AcceptAsync(); using var limit=new CancellationTokenSource(1000); int n=await client.ReceiveAsync(buffer,SocketFlags.None,limit.Token); string command=Encoding.ASCII.GetString(buffer,0,n).Trim(); if(IsValid(command)) waiting.Enqueue(command); }
    catch(OperationCanceledException) { } catch(ObjectDisposedException) { return; } catch(SocketException) { await Task.Delay(200); }
   }
  }
  internal static bool Send(string command) {
   if(!IsValid(command)) return false;
   for(int i=0;i<20;i++) { try { using var s=new Socket(AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified); s.Connect(new UnixDomainSocketEndPoint(Address)); s.Send(Encoding.ASCII.GetBytes(command)); return true; } catch(SocketException) { Thread.Sleep(50); } }
   return false;
  }
  internal string Poll()=>waiting.TryDequeue(out string command)?command:null;
  public void Dispose() { }
 }

 static class OtherTools {
  internal enum Kind { Script,Service,App } internal sealed class Conflict { internal string Name,Service; internal Kind Kind; internal bool Running; }
  static readonly string[] Engines={"nfqws","nfqws2","tpws","ciadpi","spoofdpi","spoof-dpi"}, Services={"zapret.service","zapret2.service","byedpi.service","spoofdpi.service"};
  internal static Conflict Running() {
   try {
    foreach(string dir in Directory.GetDirectories("/proc")) { if(!Int32.TryParse(Path.GetFileName(dir),out _)) continue; string name; try { name=File.ReadAllText(dir+"/comm").Trim(); } catch(Exception) { continue; } if(Array.IndexOf(Engines,name)<0) continue;
     string unit=null; try { string group=File.ReadAllText(dir+"/cgroup"); int at=group.IndexOf("/system.slice/",StringComparison.Ordinal); if(at>=0) unit=group[(at+14)..].Split('/','\n')[0]; } catch(Exception) { } return new Conflict { Name=name,Service=unit,Kind=unit==null?Kind.App:Kind.Service,Running=true }; }
   } catch(Exception) { }
   return null;
  }
  internal static Conflict Installed() { foreach(string s in Services) if(File.Exists("/etc/systemd/system/multi-user.target.wants/"+s)) return new Conflict { Name=s,Service=s,Kind=Kind.Service }; return null; }
  internal static string Short(Conflict c)=>c.Running?L.T("Başka bir DPI motoru çalışıyor"):L.T("Başka bir DPI motoru kurulu");
  internal static string Message(Conflict c)=>Short(c)+"\n\n"+(c.Running?L.T("GoodbyeDPI Tray ile aynı anda çalışırsa ikisi de düzgün çalışmaz."):L.T("Bilgisayar açılınca kendiliğinden başlayabilir ve GoodbyeDPI Tray ile çakışabilir."))+" "+(c.Kind==Kind.Service?L.T("Bir sistem hizmeti olarak çalışıyor. Terminalden kapatabilirsin:")+" sudo systemctl disable --now "+c.Service:L.T("Onu başlatan uygulamayı kapat ya da kaldır, sonra tekrar dene."));
  internal static void Show(IWin32Window owner,Conflict c)=>AppMessage.Show(owner,Message(c),L.T("Çakışan uygulama"),MessageBoxButtons.OK,c.Running?MessageBoxIcon.Warning:MessageBoxIcon.Information);
 }

 // The package manager updates the app; a new version only opens the release page.
 sealed class UpdateAsset { internal string Url,Digest,Version,SignatureUrl; internal long Size; }
 static class UpdateDownload { internal static bool ValidUrl(string url)=>false; internal static void CleanOld() { } }
 sealed class UpdateDownloadForm : Form { internal UpdateDownloadForm(bool dark,UpdateAsset asset) { } }

 static class Program {
  internal static readonly Icon AppIcon=LoadIcon(); static readonly Dictionary<int,Bitmap> logos=new();
  static Icon LoadIcon() { using var stream=typeof(Program).Assembly.GetManifestResourceStream("GoodbyeTray.AppIcon"); return new Icon(stream,128,128); }
  internal static Bitmap Logo(int size) {
   size=Math.Max(8,Math.Min(256,size)); if(logos.TryGetValue(size,out var known)) return known; var bitmap=new Bitmap(size*2,size*2,System.Drawing.Imaging.PixelFormat.Format32bppPArgb); // twice the size stays sharp on scaled screens
   using(var stream=typeof(Program).Assembly.GetManifestResourceStream("GoodbyeTray.AppIcon")) using(var icon=new Icon(stream,size*2,size*2)) using(var frame=icon.ToBitmap()) using(var g=Graphics.FromImage(bitmap)) { g.InterpolationMode=InterpolationMode.HighQualityBicubic; g.DrawImage(frame,new Rectangle(0,0,size*2,size*2)); }
   return logos[size]=bitmap;
  }
  internal const string ServiceName="GoodbyeDPI", Dns=" --dns"; internal const int ProfileCount=7;
  internal static string[] Names=>new[]{L.T("Arx · önerilen"),L.T("Nyx · DNS'siz"),L.T("Kitsune · DNS'siz"),L.T("Nyx · DNS ile"),L.T("Kitsune · DNS ile"),L.T("Raijin · DNS ile"),L.T("Raijin · DNS'siz")};
  // Which profiles redirect DNS is all the windows read from these; gdpi holds the engine's own options.
  internal static readonly string[] Args={Dns,"","",Dns,Dns,Dns,""}; static readonly int[] order={0,3,1,4,2,5,6};
  internal static string MotorName(int profile)=>"GoodbyeDPI"; internal static int[] MotorProfiles(int profile)=>(int[])order.Clone(); internal static int[] DisplayOrder()=>(int[])order.Clone();
  internal static string Describe(int p) {
   if(p<0 || p>=ProfileCount) return null;
   string work=p==0?L.T("Önerilen ayar: isteği böler, önüne kısa ömürlü sahte bir paket koyar (TTL 5). Önce bunu dene."):p==1 || p==3?L.T("Sahte paketleri kısa ömürlü gönderir (TTL 3)."):p==2 || p==4?L.T("İsteği böler, sahte paketin ömrünü siteye göre ayarlar. Sayfalar yavaş açılıyorsa dene."):L.T("İsteği böler, sahte paketleri bozuk gönderir. Diğerleri işe yaramazsa dene.");
   return work+"\n"+(Args[p]==Dns?L.T("DNS'i kendisi yönlendirir."):L.T("DNS'e dokunmaz."));
  }
  internal static string InstallDir=>Environment.GetEnvironmentVariable("GDPI_LIB") ?? "/usr/lib/goodbyedpi-tray"; internal static string Engine=>InstallDir+"/goodbyedpi-engine"; internal static string EngineFor(int profile)=>Engine;
  internal static void ValidateEngine(int profile) { if(!File.Exists(Engine)) throw new FileNotFoundException(L.T("Motor dosyaları eksik. Güncel kurucuyla uygulamayı onar."),Engine); }
  internal static string ServicePath()=>Linux.Installed?Engine:null; internal static int Profile()=>Linux.Installed?Linux.Profile():-1; internal static int OwnedProfile()=>Profile();
  internal static void RequireOwned() { if(Profile()<0) throw new InvalidOperationException(L.T("Bu uygulamanın hizmeti bulunamadı. GoodbyeDPI-Installer.exe ile kur ya da onar.")); }
  internal static void WaitForServiceHostExit() { } internal static void Sc(string arguments)=>throw new NotSupportedException(); internal static void Configure(int profile)=>throw new NotSupportedException();
  internal static void CheckOtherEngines() { if(OtherTools.Running()!=null) throw new InvalidOperationException(L.T("Başka bir DPI motoru çalışıyor. İkisi aynı anda çalışamaz; onu başlatan uygulamayı kapat ya da kaldır, sonra tekrar dene.")); }
  internal static void Start() { if(Linux.Status()==ServiceControllerStatus.Running && Linux.BreakEnd()==null) return; CheckOtherEngines(); ValidateEngine(0); Linux.Control("start"); }
  internal static void Stop()=>Linux.Control("stop");
  internal static ApplicationContext Ui;

  static int Main(string[] args) {
   try {
    // --language, --theme and --profile are for previews, so one picture can be compared with the Windows app's.
    if(args.Length>=2 && args[0]=="--preview") return Previews.Make(args);
    string command=args.Length==2 && args[0]=="--action"?args[1]:"show"; bool quiet=Array.IndexOf(args,"--tray")>=0;
    if(args.Length>0 && !quiet && args[0]!="--action" || !AppCommands.IsValid(command)) { Console.Error.WriteLine("goodbyedpi-tray [--tray | --action "+String.Join("|",WindowsIntegration.Actions)+"]"); return 2; }
    FileStream only; try { only=new FileStream(Path.Combine(Linux.Runtime,"goodbyedpi-tray.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None); } catch(IOException) { return quiet || AppCommands.Send(command)?0:1; }
    using(only) {
     if(command=="exit") return 0; Linux.FirstStart(); if(quiet && !WindowsIntegration.TrayStartupEnabled()) return 0;
     Texts.Apply(); Application.Begin();
     var form=new MainForm(true); if(quiet) { form.WindowState=FormWindowState.Minimized; form.ShowInTaskbar=false; form.BeginStartupNotification(); } else form.Shown+=delegate { form.DispatchCommand(command); }; form.Shown+=delegate { form.BeginInvoke(new Action(form.ShowStartupReleaseNotes)); };
     Ui=new ApplicationContext(form); try { Application.Run(Ui); } finally { Ui.MainForm?.Dispose(); Ui=null; Toast.End(); }
    }
    return 0;
   } catch(Exception ex) { AppInfo.Log(ex.ToString()); Console.Error.WriteLine(ex); return 1; }
  }
 }
 // The texts that speak of Windows or its installer, as they read on Linux: Turkish, English, Russian.
 static class Texts {
  static void Say(string key,string tr,string en,string ru) { L.Turkish[key]=tr; L.Table[key]=new[]{en,ru}; }
  internal static void Apply() {
   Say("Windows açıldığında GoodbyeDPI'ı başlat","Bilgisayar açılınca başlat","Start GoodbyeDPI with the computer","Запускать GoodbyeDPI вместе с компьютером");
   Say("Windows izin isteyebilir, bekle…","Sistem izin isteyebilir, bekle…","The system may ask for permission, please wait…","Система может запросить разрешение, подожди…");
   Say("Windows izni onaylanmadı, hiçbir şey değişmedi.","İzin onaylanmadı; hiçbir şey değişmedi.","Permission wasn't granted; nothing changed.","Разрешение не получено, ничего не изменилось.");
   Say("GoodbyeDPI'ı komut satırıyla uğraşmadan açıp kapatmak, profil değiştirmek ve Windows'la birlikte başlatmak için yapıldı.","GoodbyeDPI'ı komut satırıyla uğraşmadan açıp kapatabilmen, profil değiştirebilmen ve bilgisayarla birlikte başlatabilmen için yapıldı.","Made to turn GoodbyeDPI on and off, switch profiles and start it with the computer without touching the command line.","Создано, чтобы включать и выключать GoodbyeDPI, менять профили и запускать его вместе с компьютером без командной строки.");
   Say("Windows'a uy","Sisteme uy","Follow the system","Как в системе");
   Say("DNS'i kendisi yönlendirir, Windows ayarların değişmez.","DNS'i kendisi yönlendirir, sistem ayarların değişmez.","It redirects DNS itself; your system settings stay the same.","Сам перенаправляет DNS; настройки системы не меняются.");
   Say("GoodbyeDPI-Installer.exe'yi açıp kurman gerekiyor.","goodbyedpi-tray paketini kurman gerekiyor.","Install the goodbyedpi-tray package.","Установи пакет goodbyedpi-tray.");
   Say("Bu uygulamanın hizmeti bulunamadı. GoodbyeDPI-Installer.exe ile kur ya da onar.","Uygulamanın hizmeti bulunamadı. goodbyedpi-tray paketini yeniden kur.","This app's service wasn't found. Reinstall the goodbyedpi-tray package.","Служба приложения не найдена. Переустанови пакет goodbyedpi-tray.");
   foreach(string old in new[]{"Çıktı okunamadı. Kurulum dosyasıyla güncellemeyi dene.","GoodbyeDPI hizmeti isteği uygulamadı. Kurulum dosyasıyla güncellemeyi dene.","Mola başlayamadı. Kurulum dosyasıyla uygulamayı güncellemeyi dene.","Site listesi güncellenemedi. Kurulum dosyasıyla uygulamayı güncellemeyi dene."}) {
    string first=old[..(old.IndexOf(". ",StringComparison.Ordinal)+1)]; var forms=L.Table.TryGetValue(old,out var f)?f:new[]{first,first}; Say(old,first+" Paketi güncellemeyi dene.",Cut(forms[0])+" Try updating the package.",Cut(forms[1])+" Попробуй обновить пакет.");
   }
   Say("Motor dosyaları eksik. Güncel kurucuyla uygulamayı onar.","Motor dosyaları eksik. goodbyedpi-tray paketini yeniden kur.","Engine files are missing. Reinstall the goodbyedpi-tray package.","Файлы движка отсутствуют. Переустанови пакет goodbyedpi-tray.");
   Say("Lisans dosyaları bulunamadı.\n\nUygulamayı kurucuyla kurduğunda burada görünür. Lisansları GitHub'daki THIRD_PARTY_NOTICES.md dosyasında da okuyabilirsin.","Lisans dosyaları bulunamadı.\n\nOnları GitHub'daki THIRD_PARTY_NOTICES.md dosyasından okuyabilirsin.","License files not found.\n\nYou can read them in THIRD_PARTY_NOTICES.md on GitHub.","Файлы лицензий не найдены.\n\nИх можно прочитать в THIRD_PARTY_NOTICES.md на GitHub.");
   Say("GoodbyeDPI bilgisayar açılınca arka planda çalışmaya devam edecek, ama simge olmadan çalıştığını göremezsin. Durumunu görmek için uygulamayı Başlat menüsünden açman gerekir.\n\nSimge yine de gizlensin mi?","GoodbyeDPI bilgisayar açılınca arka planda çalışmaya devam eder, ama simge olmadan bunu göremezsin. Durumuna bakmak için uygulamayı menüden açman gerekir.\n\nSimge yine de gizlensin mi?","GoodbyeDPI will keep running in the background when the computer starts, but without the icon you can't see it. To check it, open the app from the menu.\n\nHide the icon anyway?","GoodbyeDPI продолжит работать в фоне после запуска компьютера, но без значка этого не видно. Чтобы проверить состояние, открой приложение из меню.\n\nВсё равно скрыть значок?");
   Say("Tepsi simgesi gizlendi.","Simge gizlendi. Uygulamayı menüden açabilirsin.","The tray icon is hidden. You can open the app from the menu.","Значок скрыт. Приложение можно открыть из меню.");
   Say("Sürüm sayfası açıldı, kurucuyu oradan indirebilirsin.","Sürüm sayfası açıldı; paketi oradan indirebilirsin.","The release page is open; you can download the package there.","Страница выпуска открыта; пакет можно скачать там.");
   Say("Motor: GoodbyeDPI-Turkey 0.2.3rc3","Motor: GoodbyeDPI yöntemlerini kullanan kendi Linux motorumuz","Engine: our own Linux engine, using GoodbyeDPI's methods","Движок: собственный движок для Linux на методах GoodbyeDPI");
   Say("Bir sistem hizmeti olarak çalışıyor. Terminalden kapatabilirsin:","Bir sistem hizmeti olarak çalışıyor. Terminalden kapatabilirsin:","It runs as a system service. You can turn it off in a terminal:","Он работает как системная служба. Его можно отключить в терминале:");
   Say("Önerilen ayar: isteği böler, önüne kısa ömürlü sahte bir paket koyar (TTL 5). Önce bunu dene.","Önerilen ayar: isteği böler, önüne kısa ömürlü sahte bir paket koyar (TTL 5). Önce bunu dene.","The recommended setup: splits the request and puts a short-lived fake packet before it (TTL 5). Try this first.","Рекомендуемая настройка: делит запрос и ставит перед ним короткоживущий ложный пакет (TTL 5). Начни с неё.");
   Say("İsteği böler, sahte paketin ömrünü siteye göre ayarlar. Sayfalar yavaş açılıyorsa dene.","İsteği böler, sahte paketin ömrünü siteye göre ayarlar. Sayfalar yavaş açılıyorsa dene.","Splits the request and fits the fake packet's life to the site. Try it if pages open slowly.","Делит запрос и подбирает срок жизни ложного пакета под сайт. Попробуй, если страницы открываются медленно.");
   Say("İsteği böler, sahte paketleri bozuk gönderir. Diğerleri işe yaramazsa dene.","İsteği böler, sahte paketleri bozuk gönderir. Diğerleri işe yaramazsa dene.","Splits the request and sends broken fake packets. Try it if the others don't work.","Делит запрос и шлёт повреждённые ложные пакеты. Попробуй, если другие не помогают.");
   Say("Uygulamayı paket yöneticin kaldırır. Terminalde şunu çalıştır:","Uygulamayı paket yöneticin kaldırır. Terminalde şunu çalıştır:","Your package manager removes the app. Run this in a terminal:","Приложение удаляет менеджер пакетов. Выполни в терминале:");
   Say("Aç","Aç","Open","Открыть");
   Say("Telefonunda da kullan…","Telefonunda da kullan…","Use on your phone too…","Использовать и на телефоне…"); Say("Telefonunda da kullan","Telefonunda da kullan","Use on your phone too","Использовать и на телефоне");
   Say("Motor şu anda Tailscale cihazların için de çalışıyor. Kapatılsın mı?","Motor şu anda Tailscale cihazların için de çalışıyor. Kapatılsın mı?","The engine works for your Tailscale devices too right now. Turn it off?","Сейчас движок работает и для твоих устройств Tailscale. Выключить?");
   Say("Telefonun, Tailscale üzerinden bu bilgisayarı kullanarak engelli siteleri açabilir. Modemde port açman gerekmez; yalnızca senin Tailscale cihazların bağlanabilir.\n\nAçılsın mı? Yönetici parolan sorulacak.","Telefonun, Tailscale üzerinden bu bilgisayarı kullanarak engelli siteleri açabilir. Modemde port açman gerekmez; yalnızca senin Tailscale cihazların bağlanabilir.\n\nAçılsın mı? Yönetici parolan sorulacak.","Your phone can open blocked sites through this computer over Tailscale. No port has to be opened on your modem; only your own Tailscale devices can connect.\n\nTurn it on? You will be asked for your administrator password.","Телефон может открывать заблокированные сайты через этот компьютер по Tailscale. Открывать порт на модеме не нужно; подключиться могут только твои устройства Tailscale.\n\nВключить? Потребуется пароль администратора.");
   Say("Kapatıldı. Motor yalnızca bu bilgisayarda çalışıyor.","Kapatıldı. Motor yalnızca bu bilgisayarda çalışıyor.","Off. The engine works on this computer only.","Выключено. Движок работает только на этом компьютере.");
   Say("Açıldı. Kalan adımlar:\n\n1. Terminalde: sudo tailscale set --advertise-exit-node\n2. login.tailscale.com/admin/machines sayfasında bu bilgisayar > Edit exit node > Use as exit node\n3. Telefonda Tailscale > Exit node > bu bilgisayar","Açıldı. Kalan adımlar:\n\n1. Terminalde: sudo tailscale set --advertise-exit-node\n2. login.tailscale.com/admin/machines sayfasında bu bilgisayar > Edit exit node > Use as exit node\n3. Telefonda Tailscale > Exit node > bu bilgisayar","On. What is left:\n\n1. In a terminal: sudo tailscale set --advertise-exit-node\n2. At login.tailscale.com/admin/machines: this computer > Edit exit node > Use as exit node\n3. On the phone: Tailscale > Exit node > this computer","Включено. Осталось:\n\n1. В терминале: sudo tailscale set --advertise-exit-node\n2. На login.tailscale.com/admin/machines: этот компьютер > Edit exit node > Use as exit node\n3. На телефоне: Tailscale > Exit node > этот компьютер");
  }
  static string Cut(string text) { int at=text.IndexOf(". ",StringComparison.Ordinal); return at<0?text:text[..(at+1)]; }
 }
 // goodbyedpi-tray --preview file.png [--dark | --light] [--lang tr] [--show name]: a window as a picture, without a display.
 static class Previews {
  internal static int Make(string[] args) {
   Application.Headless=true; Motion.Override=false; Texts.Apply(); string show="main"; bool dark=Array.IndexOf(args,"--light")<0;
   for(int i=2;i+1<args.Length;i++) { if(args[i]=="--lang") L.Current=args[i+1]; if(args[i]=="--show") show=args[i+1]; }
   Application.Begin(); using var main=new MainForm(false,dark); main.Visible=true; Application.DoEvents();
   using Form other=show switch { "sites"=>new SiteListForm(dark),"report"=>new ReportForm(dark),"about"=>main.CreateAboutDialog(),"notes"=>new ReleaseNotesForm(dark,AppInfo.Version,UpdateCheck.InstalledNotes()),"console"=>new EngineConsoleForm(dark),"access"=>new AccessTestForm(dark,()=>true),_=>null };
   Form form=other ?? main; form.Visible=true; Application.DoEvents(); if(show=="message") { }
   using var bitmap=new Bitmap(form.Width,form.Height); form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size)); bitmap.Save(args[1]); return 0;
  }
 }

 static class Store {
  static string FilePath=>Path.Combine(Linux.Config,"settings"); static readonly object door=new();
  static Dictionary<string,string> Read() { var d=new Dictionary<string,string>(); try { foreach(string line in File.ReadAllLines(FilePath)) { int cut=line.IndexOf('='); if(cut>0) d[line[..cut]]=line[(cut+1)..]; } } catch(IOException) { } return d; }
  internal static string Get(string name) { if(Application.Headless) return null; lock(door) return Read().GetValueOrDefault(name); }
  internal static void Set(string name,string value) { if(Application.Headless) return; lock(door) { var d=Read(); if(value==null) d.Remove(name); else d[name]=value.Replace("\n"," "); Directory.CreateDirectory(Linux.Config); string fresh=FilePath+".new"; File.WriteAllLines(fresh,d.Select(x=>x.Key+"="+x.Value)); File.Move(fresh,FilePath,true); } }
 }
}

namespace Microsoft.Win32 {
 // The few keys the app reads and writes, each answered from where Linux keeps the same thing.
 sealed class RegistryKey : IDisposable {
  readonly string path; readonly bool machine; internal RegistryKey(string path,bool machine) { this.path=path; this.machine=machine; } public void Dispose() { }
  public RegistryKey OpenSubKey(string name)=>new(name,machine); public RegistryKey OpenSubKey(string name,bool write)=>new(name,machine);
  public RegistryKey CreateSubKey(string name)=>machine?throw new UnauthorizedAccessException():new(name,machine); public void DeleteSubKeyTree(string name,bool mustExist) { }
  public object GetValue(string name)=>GetValue(name,null);
  public object GetValue(string name,object other) {
   if(machine) return name switch { "ImagePath"=>GoodbyeTray.Program.ServicePath(),"Start"=>GoodbyeTray.Linux.AtStartup?2:3,"BlockQuic"=>GoodbyeTray.Linux.Setting("quic","block")=="allow"?0:1,"Dns"=>Int32.TryParse(GoodbyeTray.Linux.Setting("dns","2"),out int d)?d:other,"SitesOnly"=>GoodbyeTray.Linux.Setting("sites","blocked")=="all"?0:1,"Sites"=>GoodbyeTray.Linux.Lines("sites"),"SitesOff"=>GoodbyeTray.Linux.Lines("groups-off"),_=>other };
   if(path.EndsWith(@"CurrentVersion\Run")) return GoodbyeTray.Linux.AutostartOn?"on":other; if(path.Contains("StartupApproved")) return other;
   if(name=="AppsUseLightTheme") return System.Windows.Forms.Application.DesktopIsDark?0:1;
   return GoodbyeTray.Store.Get(name) ?? other;
  }
  public void SetValue(string name,object value)=>SetValue(name,value,default);
  public void SetValue(string name,object value,RegistryValueKind kind) { if(path.EndsWith(@"CurrentVersion\Run")) GoodbyeTray.Linux.Autostart(true); else if(path.Contains("StartupApproved")) GoodbyeTray.Linux.Autostart(false); else GoodbyeTray.Store.Set(name,Convert.ToString(value,CultureInfo.InvariantCulture)); }
  public void DeleteValue(string name,bool mustExist) { if(path.EndsWith(@"CurrentVersion\Run")) GoodbyeTray.Linux.Autostart(false); else if(!path.Contains("StartupApproved")) GoodbyeTray.Store.Set(name,null); }
 }
 static class Registry { internal static readonly RegistryKey CurrentUser=new("",false),LocalMachine=new("",true); }
 public sealed class UserPreferenceChangedEventArgs : EventArgs { } public delegate void UserPreferenceChangedEventHandler(object sender,UserPreferenceChangedEventArgs e);
 static class SystemEvents { internal static event UserPreferenceChangedEventHandler UserPreferenceChanged; internal static void Raise()=>UserPreferenceChanged?.Invoke(null,new()); }
}
namespace System.ServiceProcess {
 public enum ServiceControllerStatus { Stopped=1,StartPending,StopPending,Running,ContinuePending,PausePending,Paused }
 public class TimeoutException : Exception { }
 sealed class ServiceController : IDisposable {
  public ServiceController(string name) { } public void Dispose() { } public void Refresh() { } public ServiceControllerStatus Status=>GoodbyeTray.Linux.Status();
  public void Stop()=>GoodbyeTray.Linux.Control("stop");
  public void Start(string[] request) { // as EngineRequest.Apply takes it
   string v=request[1]; GoodbyeTray.Linux.Control(request[0] switch { "--set-profile"=>new[]{"profile",v},"--set-start"=>new[]{"autostart",v=="auto"?"on":"off"},"--set-quic"=>new[]{"quic",v},"--set-dns"=>new[]{"dns",v},"--set-sites"=>new[]{"sites",v=="on"?"blocked":"all"},"--add-site"=>new[]{"sites","add",v},"--remove-site"=>new[]{"sites","remove",v},"--group-on"=>new[]{"sites","group",v,"on"},"--group-off"=>new[]{"sites","group",v,"off"},_=>throw new ArgumentException(request[0]) });
  }
  public void ExecuteCommand(int code) {
   GoodbyeTray.Linux.Control(code switch { 150=>new[]{"autostart","on"},151=>new[]{"autostart","off"},152=>new[]{"quic","on"},153=>new[]{"quic","off"},157=>new[]{"sites","blocked"},158=>new[]{"sites","all"},160=>new[]{"pause","5"},161=>new[]{"pause","15"},>=170 and <180=>new[]{"dns",(code-170).ToString()},>=128 and <140=>new[]{"profile",(code-128).ToString()},_=>throw new ArgumentException(code.ToString()) });
  }
  public void WaitForStatus(ServiceControllerStatus want,TimeSpan limit) { var clock=Stopwatch.StartNew(); while(Status!=want) { if(clock.Elapsed>limit) throw new TimeoutException(); Thread.Sleep(150); } }
 }
}
namespace System.Media { sealed class SystemSound { public void Play() { } } static class SystemSounds { public static readonly SystemSound Asterisk=new(),Beep=new(),Exclamation=new(),Hand=new(),Question=new(); } }
namespace System.Web.Script.Serialization {
 // Objects as dictionaries, arrays as object[], as the framework's own class gives them.
 sealed class JavaScriptSerializer {
  public int MaxJsonLength { get; set; }
  public object DeserializeObject(string json) { using var doc=Text.Json.JsonDocument.Parse(json); return Value(doc.RootElement); }
  static object Value(Text.Json.JsonElement e)=>e.ValueKind switch { Text.Json.JsonValueKind.Object=>e.EnumerateObject().GroupBy(p=>p.Name).ToDictionary(p=>p.Key,p=>Value(p.Last().Value)),Text.Json.JsonValueKind.Array=>e.EnumerateArray().Select(Value).ToArray(),Text.Json.JsonValueKind.String=>e.GetString(),Text.Json.JsonValueKind.Number=>e.TryGetInt64(out long n)?n:e.GetDouble(),Text.Json.JsonValueKind.True=>true,Text.Json.JsonValueKind.False=>false,_=>null };
  public string Serialize(object value) { using var stream=new MemoryStream(); using(var w=new Text.Json.Utf8JsonWriter(stream)) Write(w,value); return Encoding.UTF8.GetString(stream.ToArray()); }
  static void Write(Text.Json.Utf8JsonWriter w,object v) {
   switch(v) { case null: w.WriteNullValue(); break; case string s: w.WriteStringValue(s); break; case bool b: w.WriteBooleanValue(b); break; case IDictionary<string,object> d: w.WriteStartObject(); foreach(var p in d) { w.WritePropertyName(p.Key); Write(w,p.Value); } w.WriteEndObject(); break; case System.Collections.IEnumerable list: w.WriteStartArray(); foreach(object i in list) Write(w,i); w.WriteEndArray(); break; default: w.WriteRawValue(Convert.ToString(v,CultureInfo.InvariantCulture)); break; }
  }
 }
}
