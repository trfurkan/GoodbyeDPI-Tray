using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Drawing;
using System.IO;
using System.ServiceProcess;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GoodbyeTray {
 // Finds the app behind a DPI engine another tool started, so the user knows what to close. It only reads the process
 // tree and the list of running services, which normal users can see, and walks up from the engine: the first service
 // or app found owns it. Nothing is named after a particular tool, so new ones are covered too.
 static class EngineOwner {
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
  struct ProcessEntry { public int Size,Usage,ProcessId; public IntPtr HeapId; public int ModuleId,Threads,ParentId,Priority,Flags; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string ExeFile; }
  [StructLayout(LayoutKind.Sequential)]
  struct ServiceEntry { public IntPtr Name,DisplayName; public int Type,State,Controls,ExitCode,SpecificExitCode,CheckPoint,WaitHint,ProcessId,Flags; }
  [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr CreateToolhelp32Snapshot(int flags,int processId);
  [DllImport("kernel32.dll",EntryPoint="Process32FirstW",CharSet=CharSet.Unicode)] static extern bool First(IntPtr snapshot,ref ProcessEntry entry);
  [DllImport("kernel32.dll",EntryPoint="Process32NextW",CharSet=CharSet.Unicode)] static extern bool Next(IntPtr snapshot,ref ProcessEntry entry);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
  [DllImport("advapi32.dll",EntryPoint="OpenSCManagerW",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr OpenManager(string machine,string database,int access);
  [DllImport("advapi32.dll",EntryPoint="EnumServicesStatusExW",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool EnumServices(IntPtr manager,int level,int type,int state,IntPtr buffer,int size,out int needed,out int count,ref int resume,string group);
  [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr handle);
  // Hosts and shells say nothing about who started the engine; a script shell means a .bat or .cmd file did.
  static readonly string[] Scripts={"cmd.exe","powershell.exe","pwsh.exe","wscript.exe","cscript.exe","conhost.exe"};
  static readonly string[] Stops={"explorer.exe","services.exe","svchost.exe","wininit.exe","System"};
  internal static string Name(int engine) { var owner=Find(engine); return owner==null || owner.Ours?null:owner.Name; }
  // Who runs an engine: our own service, another service (with its service name), an app, or a script.
  internal sealed class Owner { internal string Name,Service; internal bool Ours,Script; }
  internal static Owner Find(int engine) {
   try {
    var parents=new Dictionary<int,int>(); var files=new Dictionary<int,string>();
    IntPtr snapshot=CreateToolhelp32Snapshot(2,0); // TH32CS_SNAPPROCESS
    if(snapshot==IntPtr.Zero || snapshot==new IntPtr(-1)) return null;
    try { var entry=new ProcessEntry { Size=Marshal.SizeOf(typeof(ProcessEntry)) }; for(bool more=First(snapshot,ref entry);more;more=Next(snapshot,ref entry)) { parents[entry.ProcessId]=entry.ParentId; files[entry.ProcessId]=entry.ExeFile; } }
    finally { CloseHandle(snapshot); }
    var services=Services();
    for(int step=0,current=engine;step<5 && current>4;step++) {
     string[] service; string file; files.TryGetValue(current,out file);
     // A shared host above the engine (Task Scheduler's svchost) carries unrelated services; it does not own the engine.
     if(step>0 && file!=null && Array.Exists(Stops,s => s.Equals(file,StringComparison.OrdinalIgnoreCase))) break;
     if(services.TryGetValue(current,out service)) return new Owner { Name=service[1],Service=service[0],Ours=step>0 && String.Equals(service[0],Program.ServiceName,StringComparison.OrdinalIgnoreCase) };
     if(step>0 && file!=null) {
      // Above a script shell sits whatever opened it (Explorer, a terminal), which is not the tool itself.
      if(Array.Exists(Scripts,s => s.Equals(file,StringComparison.OrdinalIgnoreCase))) return new Owner { Name=L.T("bir komut dosyası (.bat/.cmd)"),Script=true };
      return new Owner { Name=Describe(current,file) };
     }
     int parent; if(!parents.TryGetValue(current,out parent) || parent==current) break; current=parent;
    }
    return null;
   } catch(Exception) { return null; }
  }
  // Running services by process, for callers outside this class.
  internal static Dictionary<int,string[]> RunningServices() { try { return Services(); } catch(Exception) { return new Dictionary<int,string[]>(); } }
  // An app's own description ("SplitWire Turkey"), else its file name without .exe.
  static string Describe(int processId,string file) {
   try { using(var process=Process.GetProcessById(processId)) { var info=FileVersionInfo.GetVersionInfo(process.MainModule.FileName); string text=!String.IsNullOrWhiteSpace(info.FileDescription)?info.FileDescription:info.ProductName; if(!String.IsNullOrWhiteSpace(text)) return text.Trim(); } }
   catch(Exception) { } // An elevated or exited process cannot be read; its file name still says enough.
   return Path.GetFileNameWithoutExtension(file);
  }
  // Running services by process: their name and display name.
  static Dictionary<int,string[]> Services() {
   var result=new Dictionary<int,string[]>();
   IntPtr manager=OpenManager(null,null,4); // SC_MANAGER_ENUMERATE_SERVICE
   if(manager==IntPtr.Zero) return result;
   IntPtr buffer=IntPtr.Zero;
   try {
    int needed,count,resume=0;
    EnumServices(manager,0,0x30,1,IntPtr.Zero,0,out needed,out count,ref resume,null); // SC_ENUM_PROCESS_INFO, SERVICE_WIN32, SERVICE_ACTIVE
    if(needed<=0) return result;
    buffer=Marshal.AllocHGlobal(needed); resume=0;
    if(!EnumServices(manager,0,0x30,1,buffer,needed,out needed,out count,ref resume,null)) return result;
    int size=Marshal.SizeOf(typeof(ServiceEntry));
    for(int i=0;i<count;i++) {
     var entry=(ServiceEntry)Marshal.PtrToStructure(new IntPtr(buffer.ToInt64()+(long)i*size),typeof(ServiceEntry));
     if(entry.ProcessId!=0 && !result.ContainsKey(entry.ProcessId)) result[entry.ProcessId]=new[]{Marshal.PtrToStringUni(entry.Name),Marshal.PtrToStringUni(entry.DisplayName)};
    }
   } finally { if(buffer!=IntPtr.Zero) Marshal.FreeHGlobal(buffer); CloseServiceHandle(manager); }
   return result;
  }
 }
 static class Program {
  internal static readonly Icon AppIcon=LoadIcon();
  // The logo at an exact pixel size, for drawing inside the window. Graphics.DrawIcon shrinks the 128 px frame with
  // nearest-neighbor sampling, which looks jagged; this takes the closest frame of the .ico and scales it smoothly.
  static readonly System.Collections.Generic.Dictionary<int,Bitmap> logos=new System.Collections.Generic.Dictionary<int,Bitmap>();
  internal static Bitmap Logo(int size) {
   size=Math.Max(8,Math.Min(256,size)); Bitmap cached;
   if(logos.TryGetValue(size,out cached)) return cached;
   var bitmap=new Bitmap(size,size,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
   using(var stream=typeof(Program).Assembly.GetManifestResourceStream("GoodbyeTray.AppIcon")) using(var icon=new Icon(stream,size,size)) using(var frame=icon.ToBitmap()) using(var g=Graphics.FromImage(bitmap)) {
    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.HighQuality; g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    g.DrawImage(frame,new Rectangle(0,0,size,size));
   }
   logos[size]=bitmap; return bitmap;
  }
  static Icon LoadIcon() { using(var stream=typeof(Program).Assembly.GetManifestResourceStream("GoodbyeTray.AppIcon")) using(var icon=new Icon(stream,128,128)) return (Icon)icon.Clone(); }
  internal const string ServiceName = "GoodbyeDPI";
  internal const string Dns = " --dns-addr 77.88.8.8 --dns-port 1253 --dnsv6-addr 2a02:6b8::feed:0ff --dnsv6-port 1253";
  // IDs 0..6 are persisted by older installations; never reorder them.
  internal const int ProfileCount=7;
  // Ids 7..11 belonged to the experimental Zapret engine, which never shipped in a release. A service still set to one
  // stays ours and moves to profile 0 on update (UpgradeProfile).
  const int KnownIds=12;
  // Built on each read so a language change in place shows the names in the new language.
  internal static string[] Names { get { return new string[]{L.T("Arx · önerilen"), L.T("Nyx · DNS'siz"), L.T("Kitsune · DNS'siz"), L.T("Nyx · DNS ile"), L.T("Kitsune · DNS ile"), L.T("Raijin · DNS ile"), L.T("Raijin · DNS'siz")}; } }
  // The -5 and -9 modesets skip packets over 1200 bytes. Chromium browsers open a connection with a ~2 KB TLS hello (the
  // post-quantum key share), so its first segment, which carries the site name, goes out at ~1460 bytes untouched and
  // the site is blocked. A 1600 byte limit covers a full segment. The value needs "=": the option's argument is optional.
  const string Hello=" --max-payload=1600";
  internal static readonly string[] Args = {"-5 --set-ttl 5" + Hello + Dns, "--set-ttl 3", "-5" + Hello, "--set-ttl 3" + Dns, "-5" + Hello + Dns, "-9" + Hello + Dns, "-9" + Hello};
  // The same profile as releases before 1.26.12.10 and GoodbyeDPI's own scripts write it, without the larger payload limit.
  static string OldArgs(int profile) { return Args[profile].Replace(Hello,""); }
  internal static int UpgradeProfile(int profile) { return profile>=0 && profile<Args.Length?profile:0; }
  internal static string MotorName(int profile) { return "GoodbyeDPI"; }
  // GoodbyeDPI profiles are shown in the order worth trying, each with DNS first. The ids themselves never change (see above).
  static readonly int[] GoodbyeOrder={0,3,1,4,2,5,6};
  internal static int[] MotorProfiles(int profile) { return (int[])GoodbyeOrder.Clone(); }
  // The hover text for a GoodbyeDPI profile: what it does and how it treats DNS. The name's meaning is shown under the
  // picker instead.
  internal static string Describe(int profile) {
   if(profile<0 || profile>=ProfileCount) return null;
   string work=profile==0?L.T("GoodbyeDPI-Turkey'nin standart ayarı (Mod 5, TTL 5). Önce bunu dene."):profile==1 || profile==3?L.T("Sahte paketleri kısa ömürlü gönderir (TTL 3)."):profile==2 || profile==4?L.T("TTL kullanmaz (Mod 5). Sayfalar yavaş açılıyorsa dene."):L.T("Mod 9 ayarı. Diğerleri işe yaramazsa dene.");
   return work+"\n"+(Args[profile].EndsWith(Dns)?L.T("DNS'i kendisi yönlendirir."):L.T("DNS'e dokunmaz."));
  }
  // Every profile in the order menus show them.
  internal static int[] DisplayOrder() { return (int[])GoodbyeOrder.Clone(); }
  internal static string EngineFor(int profile) { if(profile<0 || profile>=Args.Length) throw new ArgumentOutOfRangeException("profile"); return Engine; }
  internal static void ValidateEngine(int profile) { string path=EngineFor(profile); if(!File.Exists(path)) throw new FileNotFoundException(L.T("Motor dosyaları eksik. Güncel kurucuyla uygulamayı onar."),path); }
  // Another tool's engine usually runs as a service, so a normal user may not open it: that still means it is running.
  // The message names no product; the app behind it goes to the log only.
  internal static void CheckOtherEngines() {
   foreach(string name in new[]{"goodbyedpi","winws","winws2"}) foreach(var process in Process.GetProcessesByName(name)) using(process) {
    bool running; try { running=!process.HasExited; } catch(System.ComponentModel.Win32Exception) { running=true; } catch(InvalidOperationException) { running=false; }
    if(running) { string owner=EngineOwner.Name(process.Id); if(owner!=null) AppInfo.Log("Diğer DPI motoru: "+owner); throw new InvalidOperationException(OtherEngineMessage()); }
   }
  }
  internal static string OtherEngineMessage() { return L.T("Başka bir DPI motoru çalışıyor. İkisi aynı anda çalışamaz; onu başlatan uygulamayı kapat ya da kaldır, sonra tekrar dene."); }
  internal static string DefaultInstallDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GoodbyeDPI Tray"); } }
  static string installDir;
  // The folder the installer recorded (HKLM, admin-only), else Program Files. A first install with a chosen folder sets it before copying.
  internal static string InstallDir {
   get { if(installDir==null) installDir=RegisteredInstallDir() ?? DefaultInstallDir; return installDir; }
   set { installDir=Path.GetFullPath(value).TrimEnd('\\'); }
  }
  static string RegisteredInstallDir() {
   try {
    using(var key=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\GoodbyeDPITray")) {
     string location=key==null?null:key.GetValue("InstallLocation") as string;
     if(String.IsNullOrEmpty(location) || !Path.IsPathRooted(location) || location.StartsWith(@"\\")) return null;
     location=Path.GetFullPath(location).TrimEnd('\\');
     return File.Exists(Path.Combine(location,"GoodbyeDPI.Tray.exe"))?location:null;
    }
   } catch(Exception ex) { AppInfo.Log("Kurulum konumu okunamadı: "+ex.Message); return null; }
  }
  internal static string Engine { get { return Path.Combine(InstallDir, Environment.Is64BitOperatingSystem ? "x86_64" : "x86", "goodbyedpi.exe"); } }
  internal static string Binary(int profile) { return "\""+Path.Combine(InstallDir,"GoodbyeDPI.Tray.exe")+"\" --engine-service "+profile; }
  internal static string LegacyBinary(int profile) { return profile<ProfileCount?"\""+Engine+"\" "+Args[profile]:null; }
  internal static void Configure(int profile) { ValidateEngine(profile); Sc("config GoodbyeDPI binPath= \"\\\""+Path.Combine(InstallDir,"GoodbyeDPI.Tray.exe")+"\\\" --engine-service "+profile+"\""); }
  // A key without ImagePath is a leftover (e.g. a service deleted before reboot), not an installed service.
  // Windows' default service permissions plus start (RP) and stop (WP) for signed-in users (IU). They already have
  // user-defined control (CR), which carries profile and startup requests. Changing the configuration stays admin-only.
  internal const string ServiceSecurity="D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWRPWPLOCRRC;;;IU)(A;;CCLCSWLOCRRC;;;SU)";
  internal static void GrantUserControl() { Sc("sdset GoodbyeDPI "+ServiceSecurity); }
  internal static string ServicePath() { using(var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\GoodbyeDPI")) { string path = key == null ? null : Convert.ToString(key.GetValue("ImagePath", null)); return String.IsNullOrWhiteSpace(path) ? null : path; } }
  internal static int OwnedProfile() { return OwnedProfileFromPath(ServicePath()); }
  internal static int Profile() { int profile=OwnedProfile(); return profile<Args.Length?profile:-1; }
  internal static int OwnedProfileFromPath(string path) { if(path==null) return -1; for(int i=0;i<KnownIds;i++) if(String.Equals(path,Binary(i),StringComparison.OrdinalIgnoreCase) || String.Equals(path,LegacyBinary(i),StringComparison.OrdinalIgnoreCase) || i<ProfileCount && String.Equals(path,"\""+Engine+"\" "+OldArgs(i),StringComparison.OrdinalIgnoreCase)) return i; return -1; }
  // Another GoodbyeDPI service (e.g. GoodbyeDPI-Turkey's service_install script). Returns the matching profile so a takeover keeps the user's choice.
  internal static int ForeignProfile() { string path = ServicePath(); return path == null || OwnedProfile() >= 0?-1:ForeignProfileFromPath(path); }
  internal static int ForeignProfileFromPath(string path) { for(int i=0;i<ProfileCount;i++) if(path.EndsWith(" "+Args[i],StringComparison.OrdinalIgnoreCase) || path.EndsWith(" "+OldArgs(i),StringComparison.OrdinalIgnoreCase)) return i; return 0; }
  internal static void RequireOwned() { if(OwnedProfile()<0) { string path = ServicePath(); throw new InvalidOperationException(path == null ? L.T("Bu uygulamanın hizmeti bulunamadı. GoodbyeDPI-Installer.exe ile kur ya da onar.") : L.T("Bilgisayarda başka bir GoodbyeDPI hizmeti var, ona dokunulmadı. Önce onu kaldır, sonra tekrar dene.\nHizmetin yolu: ") + path); } }
  internal static void Sc(string args) {
   using(var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"sc.exe"), args) { UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true })) {
    string output=p.StandardOutput.ReadToEnd(); string error=p.StandardError.ReadToEnd(); p.WaitForExit();
    if(p.ExitCode!=0) throw new InvalidOperationException(output + error);
   }
  }
  internal static void Stop() {
   using(var svc=new ServiceController(ServiceName)) {
    svc.Refresh();
    if(svc.Status!=ServiceControllerStatus.Stopped) {
     if(svc.Status!=ServiceControllerStatus.StopPending) try { svc.Stop(); } catch(InvalidOperationException ex) { var native=ex.InnerException as System.ComponentModel.Win32Exception; if(native==null || native.NativeErrorCode!=109) throw; }
     svc.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(20));
    }
   }
   WaitForServiceHostExit();
  }
  internal static void WaitForServiceHostExit() {
   // SCM may report STOPPED just before the service host releases its executable.
   foreach(var process in Process.GetProcessesByName("GoodbyeDPI.Tray")) using(process) {
    try {
     if(process.SessionId==0 && String.Equals(process.MainModule.FileName,Path.Combine(InstallDir,"GoodbyeDPI.Tray.exe"),StringComparison.OrdinalIgnoreCase) && !process.WaitForExit(5000)) throw new IOException(L.T("Hizmet işleminin kapanması bekleniyor. Yeniden deneyin."));
    } catch(System.ComponentModel.Win32Exception ex) { if(ex.NativeErrorCode!=5) throw; } // Normal users may not inspect the SYSTEM host; SCM still serializes its state.
    catch(InvalidOperationException) { } // The process exited between enumeration and inspection.
   }
  }
  internal static void Start() { using(var svc=new ServiceController(ServiceName)) { svc.Refresh(); if(svc.Status==ServiceControllerStatus.Running) return; if(svc.Status==ServiceControllerStatus.StopPending) svc.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(20)); svc.Refresh(); if(svc.Status!=ServiceControllerStatus.StartPending) { WaitForServiceHostExit(); CheckOtherEngines(); ValidateEngine(Profile()); svc.Start(); } svc.WaitForStatus(ServiceControllerStatus.Running,TimeSpan.FromSeconds(20)); } }
  internal static void Admin(string action, int profile) {
   using(var gate=new Mutex(false,@"Global\GoodbyeDPI.Tray.ServiceOperation")) {
    bool acquired=false;
    try { try { acquired=gate.WaitOne(0); } catch(AbandonedMutexException) { acquired=true; }
     if(!acquired) throw new InvalidOperationException(L.T("Başka bir işlem sürüyor, bitmesini bekle."));
     AdminCore(action,profile);
    } finally { if(acquired) gate.ReleaseMutex(); }
   }
  }
  internal static void AdminCore(string action,int profile) {
   if(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) throw new InvalidOperationException(L.T("Yönetici izni gerekiyor."));
   if(!String.Equals(Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\'),InstallDir,StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException(L.T("Önce GoodbyeDPI-Installer.exe ile kurman gerekiyor."));
   if(action=="install") {
    if(ServicePath()!=null) throw new InvalidOperationException(L.T("GoodbyeDPI hizmeti zaten kurulu. Eskisini kaldır ya da kurulu uygulamayı aç."));
    if(Process.GetProcessesByName("goodbyedpi").Length>0) throw new InvalidOperationException(L.T("Açık GoodbyeDPI penceresini kapatıp tekrar dene."));
    Sc("create GoodbyeDPI binPath= \"\\\""+Path.Combine(InstallDir,"GoodbyeDPI.Tray.exe")+"\\\" --engine-service 0\" start= auto DisplayName= \"GoodbyeDPI Tray Engine\"");
    Sc("description GoodbyeDPI \"GoodbyeDPI Tray tarafından yönetilen Türkiye profili\"");
    GrantUserControl();
    Start(); return;
   }
   RequireOwned();
   if(action=="pause5" || action=="pause15" || (action=="start" && EngineConsole.PauseUntil()!=null)) { UserServiceControl.TryRun(action,profile); }
   else if(action=="start") Start();
   else if(action=="stop") Stop();
   else if(action=="restart") { Stop(); Start(); }
   else if(action=="profile") {
    if(profile<0 || profile>=Args.Length) throw new ArgumentOutOfRangeException("profile");
    int previous=Profile(); bool wasRunning;
    using(var svc=new ServiceController(ServiceName)) wasRunning=svc.Status==ServiceControllerStatus.Running;
    Stop();
    try { Configure(profile); if(wasRunning) Start(); }
    catch { Configure(previous); if(wasRunning) Start(); throw; }
   } else if(action=="auto-on") Sc("config GoodbyeDPI start= auto");
   else if(action=="auto-off") Sc("config GoodbyeDPI start= demand");
   else if(action=="quic-on" || action=="quic-off") { QuicBlock.Wanted=action=="quic-on"; using(var svc=new ServiceController(ServiceName)) if(svc.Status==ServiceControllerStatus.Running && EngineConsole.PauseUntil()==null) QuicBlock.Apply(); }
   else if(action=="dns") {
    if(profile<0 || profile>=DnsChoice.Names.Length) throw new ArgumentOutOfRangeException("profile");
    DnsChoice.Selected=profile;
    bool restart; using(var svc=new ServiceController(ServiceName)) restart=svc.Status==ServiceControllerStatus.Running && EngineConsole.PauseUntil()==null && DnsChoice.Uses(Profile());
    if(restart) { Stop(); Start(); }
   }
   else if(action=="sites-on" || action=="sites-off") {
    SiteList.Wanted=action=="sites-on";
    bool restart; using(var svc=new ServiceController(ServiceName)) restart=svc.Status==ServiceControllerStatus.Running && EngineConsole.PauseUntil()==null && SiteList.Uses(Profile());
    if(restart) { Stop(); Start(); }
   }
   else if(action=="remove") { Stop(); Sc("delete GoodbyeDPI"); }
   else throw new ArgumentException(L.T("Bilinmeyen işlem."));
  }
  // The running main window; a language change replaces it with one built in the new language.
  internal static ApplicationContext Ui;
  [STAThread] static int Main(string[] args) {
   if(args.Length==2 && args[0]=="--engine-service") { int profile; if(!Int32.TryParse(args[1],out profile) || profile<0 || profile>=Args.Length) return 1; ServiceBase.Run(new EngineService(profile)); return 0; }
   // The app uninstalls itself, so no installer copy has to stay in the install folder.
   if(args.Length>=1 && (args[0]=="--uninstall" || args[0]=="--remove-elevated")) return Setup.Main(args);
   Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
   // Older copies changed the language by starting a new copy and quitting; wait for it so the single-instance lock is free.
   if(args.Length==2 && args[0]=="--relaunch") {
    int pid; if(Int32.TryParse(args[1],out pid)) try { using(var previous=Process.GetProcessById(pid)) previous.WaitForExit(10000); } catch(ArgumentException) { }
    args=new string[0];
   }
   try {
    if(args.Length>1 && args[0]=="--admin") { int profile=0; if(args.Length>2 && args[2]!="--quiet") profile=Int32.Parse(args[2]); Admin(args[1],profile); return 0; }
    if(args.Length==2 && (args[0]=="--preview" || args[0]=="--preview-dark" || args[0]=="--preview-light")) { using(var form=new MainForm(false,args[0]=="--preview"?(bool?)null:args[0]=="--preview-dark")) { form.Show(); Application.DoEvents(); using(var bitmap=new Bitmap(form.Width,form.Height)) { form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size)); bitmap.Save(args[1]); } } return 0; }
    if(args.Length==2 && args[0]=="--shell-report") { WindowsIntegration.RegisterJumpList(); File.WriteAllText(args[1],WindowsIntegration.ShellStatus); return 0; }
    string command=args.Length==2 && args[0]=="--action"?args[1]:"show";
    if(!AppCommands.IsValid(command)) throw new ArgumentException(L.T("Bilinmeyen uygulama komutu."));
    // A tray start with the tray turned off would leave a running app with nothing on screen.
    if(Array.IndexOf(args,"--tray")>=0 && !WindowsIntegration.TrayStartupEnabled()) return 0;
    bool created; using(var mutex=new Mutex(true,@"Local\GoodbyeDPI.Tray.UI",out created)) {
     if(!created) { if(Array.IndexOf(args,"--tray")<0 && !AppCommands.Send(command)) { try { using(var signal=EventWaitHandle.OpenExisting(MainForm.RevealEvent)) signal.Set(); } catch(WaitHandleCannotBeOpenedException) { AppMessage.Show(L.T("Uygulama açılıyor, saatin yanındaki simgeden ulaşabilirsin."),"GoodbyeDPI"); } } return 0; }
     if(command=="exit") return 0;
     System.Threading.Tasks.Task.Run(delegate { UpdateDownload.CleanOld(); });
     // The main window runs in a context so a language change can put a newly built window in its place.
     var form=new MainForm(true); if(Array.IndexOf(args,"--tray")>=0) { form.WindowState=FormWindowState.Minimized; form.ShowInTaskbar=false; form.BeginStartupNotification(); } else form.Shown+=delegate { form.DispatchCommand(command); }; form.Shown+=delegate { form.BeginInvoke(new Action(form.ShowStartupReleaseNotes)); };
     Ui=new ApplicationContext(form);
     try { Application.Run(Ui); } finally { if(Ui.MainForm!=null) Ui.MainForm.Dispose(); Ui=null; }
    }
    return 0;
   } catch(Exception ex) { AppInfo.Log(ex.ToString()); if(Array.IndexOf(args,"--quiet")<0) AppMessage.Show(ex.Message,"GoodbyeDPI Tray",MessageBoxButtons.OK,MessageBoxIcon.Error); return 1; }
  }
 }

}
