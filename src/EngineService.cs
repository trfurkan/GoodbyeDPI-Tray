using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Threading;

namespace GoodbyeTray {
 // The child inherits a real console, so native printf output is not held in a pipe buffer.
 sealed class NativeConsoleSession : IDisposable {
  [StructLayout(LayoutKind.Sequential)] struct Coord { public short X,Y; public Coord(short x,short y) { X=x; Y=y; } }
  [StructLayout(LayoutKind.Sequential)] struct Rect { public short Left,Top,Right,Bottom; }
  [StructLayout(LayoutKind.Sequential)] struct BufferInfo { public Coord Size,Cursor; public short Attributes; public Rect Window; public Coord Maximum; }
  [StructLayout(LayoutKind.Sequential)] struct BasicLimits { public long ProcessTime,JobTime; public uint Flags; public UIntPtr Minimum,Maximum; public uint ActiveProcesses; public UIntPtr Affinity; public uint Priority,Scheduling; }
  [StructLayout(LayoutKind.Sequential)] struct IoCounters { public ulong ReadOperations,WriteOperations,OtherOperations,ReadBytes,WriteBytes,OtherBytes; }
  [StructLayout(LayoutKind.Sequential)] struct ExtendedLimits { public BasicLimits Basic; public IoCounters Io; public UIntPtr ProcessMemory,JobMemory,PeakProcessMemory,PeakJobMemory; }
  [DllImport("kernel32.dll",SetLastError=true)] static extern bool AllocConsole();
  [DllImport("kernel32.dll")] static extern bool FreeConsole();
  [DllImport("kernel32.dll")] static extern IntPtr GetConsoleWindow();
  [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window,int command);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr CreateFile(string name,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
  [DllImport("kernel32.dll",SetLastError=true)] static extern bool SetConsoleScreenBufferSize(IntPtr output,Coord size);
  [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetConsoleScreenBufferInfo(IntPtr output,out BufferInfo info);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool ReadConsoleOutputCharacter(IntPtr output,StringBuilder text,uint length,Coord origin,out uint read);
  [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr CreateJobObject(IntPtr security,string name);
  [DllImport("kernel32.dll",SetLastError=true)] static extern bool SetInformationJobObject(IntPtr job,int type,ref ExtendedLimits limits,uint length);
  [DllImport("kernel32.dll",SetLastError=true)] static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
  [DllImport("kernel32.dll",SetLastError=true)] static extern bool GenerateConsoleCtrlEvent(uint signal,uint group);
  delegate bool ConsoleControlHandler(uint signal);
  [DllImport("kernel32.dll",SetLastError=true)] static extern bool SetConsoleCtrlHandler(ConsoleControlHandler handler,bool add);
  // AllocConsole/FreeConsole resets Windows' handler table. Console.CancelKeyPress caches
  // its registration across sessions, so it cannot protect a repeatedly reattached host.
  // Keep the native delegate alive and register it for every new console. Unlike the
  // NULL/ignore handler, this does not make the child inherit an ignored Ctrl+C state.
  static readonly ConsoleControlHandler KeepHostAlive=delegate(uint signal) { return signal==0 || signal==1; };
  [DllImport("dnsapi.dll")] static extern bool DnsFlushResolverCache();
  // Answers cached before the engine started still point at the block page; drop them so redirected DNS takes effect at once.
  internal static void FlushDns() { try { DnsFlushResolverCache(); } catch(Exception ex) { AppInfo.Log("DNS önbelleği: "+ex.Message); } }
  IntPtr output,job; bool allocated,disposed;
  internal Process Child { get; private set; }
  internal void Start(string executable,string arguments) {
   if(!AllocConsole()) throw new Win32Exception(Marshal.GetLastWin32Error()); allocated=true;
   ShowWindow(GetConsoleWindow(),0);
   if(!SetConsoleCtrlHandler(KeepHostAlive,true)) throw new Win32Exception(Marshal.GetLastWin32Error());
   output=CreateFile("CONOUT$",0xC0000000,3,IntPtr.Zero,3,0,IntPtr.Zero);
   if(output==new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
   if(!SetConsoleScreenBufferSize(output,new Coord(160,500))) throw new Win32Exception(Marshal.GetLastWin32Error());
   job=CreateJobObject(IntPtr.Zero,null); if(job==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
   var limits=new ExtendedLimits(); limits.Basic.Flags=0x2000;
   if(!SetInformationJobObject(job,9,ref limits,(uint)Marshal.SizeOf(limits))) throw new Win32Exception(Marshal.GetLastWin32Error());
   Child=Process.Start(new ProcessStartInfo(executable,arguments) { UseShellExecute=false,CreateNoWindow=false,WorkingDirectory=Path.GetDirectoryName(executable),WindowStyle=ProcessWindowStyle.Hidden });
   if(!AssignProcessToJobObject(job,Child.Handle)) { int error=Marshal.GetLastWin32Error(); if(!Child.HasExited) Child.Kill(); throw new Win32Exception(error); }
  }
  internal string Read() {
   BufferInfo info; if(output==IntPtr.Zero || !GetConsoleScreenBufferInfo(output,out info)) return "";
   int width=info.Size.X,rows=Math.Min(info.Size.Y,info.Cursor.Y+1); uint read;
   var cells=new StringBuilder(width*rows);
   if(!ReadConsoleOutputCharacter(output,cells,(uint)(width*rows),new Coord(0,0),out read)) throw new Win32Exception(Marshal.GetLastWin32Error());
   string text=cells.ToString(); var result=new StringBuilder();
   for(int start=0;start<text.Length;start+=width) result.AppendLine(text.Substring(start,Math.Min(width,text.Length-start)).TrimEnd(' ','\0'));
   return result.ToString().TrimEnd('\r','\n')+Environment.NewLine;
  }
  internal void Stop() {
   if(Child==null || Child.HasExited) return;
   GenerateConsoleCtrlEvent(0,0);
   if(!Child.WaitForExit(5000)) { Child.Kill(); if(!Child.WaitForExit(5000)) throw new IOException(L.T("GoodbyeDPI motoru durdurulamadı.")); }
  }
  public void Dispose() {
   if(disposed) return; disposed=true;
   try { Stop(); } finally {
    if(job!=IntPtr.Zero) CloseHandle(job); if(Child!=null) Child.Dispose();
    if(output!=IntPtr.Zero && output!=new IntPtr(-1)) CloseHandle(output);
    // FreeConsole removes the handler; do not unregister while Ctrl+C is in flight.
    if(allocated) FreeConsole();
   }
  }
 }
 static class EngineConsole {
  internal static string ErrorPath { get { return Path.Combine(Program.InstallDir,"engine-request-error.log"); } }
  internal static void Reject(int profile,Exception error) {
   if(File.Exists(ErrorPath) && (File.GetAttributes(ErrorPath)&FileAttributes.ReparsePoint)!=0) throw new IOException("Invalid request log");
   File.WriteAllText(ErrorPath,DateTime.UtcNow.Ticks+"|"+profile+Environment.NewLine+error.Message);
  }
  internal static string RequestError(int profile,DateTime since) {
   try { string text=File.ReadAllText(ErrorPath); int end=text.IndexOf('\n'); if(end<0) return null; var parts=text.Substring(0,end).Trim().Split('|'); long ticks; int id; if(parts.Length==2 && Int64.TryParse(parts[0],out ticks) && Int32.TryParse(parts[1],out id) && id==profile && ticks>=since.Ticks) return text.Substring(end+1); } catch(IOException) {} catch(UnauthorizedAccessException) {} return null;
  }
  // The service rewrites the file twice a second; sharing it keeps a read from failing the write, and the other way round.
  internal static string ReadText() { using(var stream=new FileStream(PathName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) using(var reader=new StreamReader(stream,new UTF8Encoding(false),true)) return reader.ReadToEnd(); }
  internal static bool IsRunning(int expectedProfile) {
   try {
    int found; string state,output;
    return EngineConsoleForm.TryParse(ReadText(),out found,out state,out output) && found==expectedProfile && state=="running";
   } catch(IOException) { return false; } catch(UnauthorizedAccessException) { return false; }
  }
  internal static DateTime? PauseUntil() {
   try {
    int profile; string state,output;
    if(!EngineConsoleForm.TryParse(ReadText(),out profile,out state,out output) || state!="paused") return null;
    long ticks; if(!Int64.TryParse(output.Trim(),out ticks) || ticks<DateTime.MinValue.Ticks || ticks>DateTime.MaxValue.Ticks) return null;
    return new DateTime(ticks,DateTimeKind.Utc);
   } catch(IOException) { return null; } catch(UnauthorizedAccessException) { return null; }
  }
  internal static string PathName { get { return Path.Combine(Program.InstallDir,"engine-console.log"); } }
  internal static string Encode(int profile,string state,int pid,string output) { return "GDC1|"+profile+"|"+state+"|"+pid+Environment.NewLine+output; }
  internal static void Write(string text) {
   if(File.Exists(PathName) && (File.GetAttributes(PathName)&FileAttributes.ReparsePoint)!=0) throw new IOException(L.T("Konsol dosyası bağlantı noktası olamaz."));
   using(var stream=new FileStream(PathName,FileMode.Create,FileAccess.Write,FileShare.Read)) using(var writer=new StreamWriter(stream,new UTF8Encoding(false))) writer.Write(text);
  }
 }
 // Browsers reach Cloudflare sites such as Discord over QUIC (UDP 443), which GoodbyeDPI does not handle, so the
 // blocked handshake leaves the page loading forever. While the engine runs, a Windows Firewall rule blocks outbound
 // UDP 443; browsers then fall back to TCP, which GoodbyeDPI does handle. Failures are only logged: the engine runs regardless.
 static class QuicBlock {
  internal const string RuleName="GoodbyeDPI Tray - QUIC";
  const string SettingsKey=@"SOFTWARE\GoodbyeDPITray";
  // The user's choice (on unless turned off). Kept under HKLM so the service reads it; only the service and admins write it.
  internal static bool Wanted {
   get { try { using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(SettingsKey)) return key==null || Convert.ToInt32(key.GetValue("BlockQuic",1))!=0; } catch(Exception) { return true; } }
   set { using(var key=Microsoft.Win32.Registry.LocalMachine.CreateSubKey(SettingsKey)) key.SetValue("BlockQuic",value?1:0,Microsoft.Win32.RegistryValueKind.DWord); }
  }
  internal static void RemoveSettings() { Microsoft.Win32.Registry.LocalMachine.DeleteSubKeyTree(SettingsKey,false); }
  // Applies the choice to a running engine.
  internal static void Apply() { if(Wanted) Enable(); else Disable(); }
  internal static void Enable() { if(Netsh("show rule name=\""+RuleName+"\"")!=0) Netsh("add rule name=\""+RuleName+"\" dir=out action=block protocol=UDP remoteport=443 description=\"GoodbyeDPI Tray: tarayıcılar Discord gibi sitelere TCP ile bağlansın diye, GoodbyeDPI çalışırken QUIC engellenir.\""); }
  internal static void Disable() { if(Netsh("show rule name=\""+RuleName+"\"")==0) Netsh("delete rule name=\""+RuleName+"\""); }
  internal static bool Active { get { return Netsh("show rule name=\""+RuleName+"\"")==0; } }
  static int Netsh(string arguments) {
   try {
    using(var process=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"netsh.exe"),"advfirewall firewall "+arguments) { UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true })) {
     process.StandardOutput.ReadToEnd(); process.StandardError.ReadToEnd();
     if(!process.WaitForExit(10000)) { process.Kill(); return -1; }
     return process.ExitCode;
    }
   } catch(Exception ex) { AppInfo.Log("Güvenlik duvarı kuralı: "+ex.Message); return -1; }
  }
 }
 // DNS server the GoodbyeDPI profiles with DNS redirection use. Each answers on a non-standard port, which the
 // operator's port 53 interception does not catch. Stored under HKLM next to BlockQuic; unfiltered AdGuard when missing:
 // Yandex answers tr.rbxcdn.com (Roblox avatars and thumbnails) with a bare CNAME and no address, so its images never load.
 static class DnsChoice {
  const string SettingsKey=@"SOFTWARE\GoodbyeDPITray";
  internal static readonly string[] Names={"Yandex","AdGuard · reklamsız","AdGuard · filtresiz","Quad9 · güvenli","OpenDNS","CleanBrowsing · güvenli"};
  // OpenDNS also answers on 443, but the QUIC rule blocks outbound UDP 443, so 5353 is used.
  static readonly string[] Arguments={Program.Dns,
   " --dns-addr 94.140.14.14 --dns-port 5353 --dnsv6-addr 2a10:50c0::ad1:ff --dnsv6-port 5353",
   " --dns-addr 94.140.14.140 --dns-port 5353 --dnsv6-addr 2a10:50c0::1:ff --dnsv6-port 5353",
   " --dns-addr 9.9.9.9 --dns-port 9953 --dnsv6-addr 2620:fe::fe --dnsv6-port 9953",
   " --dns-addr 208.67.222.222 --dns-port 5353 --dnsv6-addr 2620:119:35::35 --dnsv6-port 5353",
   " --dns-addr 185.228.168.9 --dns-port 5353 --dnsv6-addr 2a0d:2a00:1::2 --dnsv6-port 5353"};
  internal const int Default=2;
  // The order the menu shows them in: the default first, Yandex last. The stored numbers above never change, so a saved choice survives.
  internal static readonly int[] Order={2,1,3,4,5,0};
  internal static int Position { get { return Array.IndexOf(Order,Selected); } }
  internal static int Selected {
   get { try { using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(SettingsKey)) { int value=key==null?Default:Convert.ToInt32(key.GetValue("Dns",Default)); return value>=0 && value<Arguments.Length?value:Default; } } catch(Exception) { return Default; } }
   set { if(value<0 || value>=Arguments.Length) throw new ArgumentOutOfRangeException("value"); using(var key=Microsoft.Win32.Registry.LocalMachine.CreateSubKey(SettingsKey)) key.SetValue("Dns",value,Microsoft.Win32.RegistryValueKind.DWord); }
  }
  internal static bool Uses(int profile) { return profile>=0 && profile<Program.Args.Length && Program.Args[profile].EndsWith(Program.Dns); }
  // The arguments the engine runs with; the stored profile arguments keep Yandex so older service paths still match.
  internal static string EngineArgs(int profile) { string args=Program.Args[profile]; return Uses(profile)?args.Substring(0,args.Length-Program.Dns.Length)+Arguments[Selected]:args; }
 }
 // A group of the ready list (shown under one heading) and a service in it with its host names.
 sealed class SiteGroup { internal readonly string Id,Title; internal readonly SiteService[] Services; internal SiteGroup(string id,string title,params SiteService[] services) { Id=id; Title=title; Services=services; } }
 sealed class SiteService { internal readonly string Name; internal readonly string[] Hosts; internal SiteService(string name,params string[] hosts) { Name=name; Hosts=hosts; } }
 // With "only blocked sites" on, GoodbyeDPI applies its tricks only to these hosts and their subdomains (--blacklist),
 // so banks, games and every other site are left untouched. The service writes the list
 // into the install folder, which only admins can change. Off when missing.
 static class SiteList {
  const string SettingsKey=@"SOFTWARE\GoodbyeDPITray";
  internal const string FileName="sites.txt";
  // The ready list, by kind of site; each service names the host names it uses. GoodbyeDPI's list covers subdomains
  // by itself (support.discord.com with discord.com), so only a service's other domains are listed, its image and video
  // servers above all: without them a page opens with its pictures missing. Only sites confirmed blocked in Turkey
  // (December 2026: OONI, line tests, court and BTK decisions reported by Bianet and others): working on a site that is
  // not blocked can break it, as it does government and bank sites. Tor, crypto exchanges, VPN sites and Steam were
  // left out: recent tests disagree, they are of no use here, or only single pages are blocked.
  internal static SiteGroup[] Groups { get { return new[]{
   new SiteGroup("chat",L.T("Sosyal"),
    new SiteService("Discord","discord.com","discord.gg","discordapp.com","discordapp.net","discord.media","discordcdn.com","discord.dev","discord.new","discord.gift","discordstatus.com","discord.co","dis.gd","discordsays.com"),new SiteService("Wattpad","wattpad.com")),
   new SiteGroup("games",L.T("Oyun"),new SiteService("Roblox","roblox.com","rbxcdn.com","rbx.com","robloxlabs.com")),
   new SiteGroup("esim",L.T("eSIM"),new SiteService("Airalo","airalo.com"),new SiteService("Holafly","holafly.com"),new SiteService("Saily","saily.com"),new SiteService("Nomad","getnomad.app")),
   new SiteGroup("adult",L.T("Belgesel"),
    new SiteService("Pornhub","pornhub.com","phncdn.com"),new SiteService("XVideos","xvideos.com","xvideos-cdn.com"),new SiteService("XNXX","xnxx.com","xnxx-cdn.com"),new SiteService("xHamster","xhamster.com","xhcdn.com"),
    new SiteService("RedTube","redtube.com","rdtcdn.com"),new SiteService("YouPorn","youporn.com","ypncdn.com"),new SiteService("OnlyFans","onlyfans.com"),new SiteService("Fansly","fansly.com"))
  }; } }
  internal static readonly string[] Hosts=AllHosts();
  static string[] AllHosts() { var list=new System.Collections.Generic.List<string>(); foreach(var group in Groups) foreach(var service in group.Services) list.AddRange(service.Hosts); return list.ToArray(); }
  internal static bool Wanted {
   get { try { using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(SettingsKey)) return key!=null && Convert.ToInt32(key.GetValue("SitesOnly",0))!=0; } catch(Exception) { return false; } }
   set { using(var key=Microsoft.Win32.Registry.LocalMachine.CreateSubKey(SettingsKey)) key.SetValue("SitesOnly",value?1:0,Microsoft.Win32.RegistryValueKind.DWord); }
  }
  internal static bool Uses(int profile) { return profile>=0 && profile<Program.Args.Length; }
  // Blocked sites only is the recommended choice. The first install, and the first update to a build that knows this,
  // switch to it once; the mark keeps a later "every site" choice from being undone by the next update.
  internal static void DefaultToBlocked() {
   using(var key=Microsoft.Win32.Registry.LocalMachine.CreateSubKey(SettingsKey)) {
    if(key.GetValue("SitesDefaultApplied")!=null) return;
    key.SetValue("SitesOnly",1,Microsoft.Win32.RegistryValueKind.DWord); key.SetValue("SitesDefaultApplied",1,Microsoft.Win32.RegistryValueKind.DWord);
   }
  }
  // Sites the user added. Kept in HKLM, which only the service and admins can write; users change it through a fixed
  // service request, and every entry is checked again when it is read.
  internal const int MaxCustom=50;
  internal static string[] Custom {
   get {
    try {
     using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(SettingsKey)) {
      var stored=key==null?null:key.GetValue("Sites") as string[]; var list=new System.Collections.Generic.List<string>();
      if(stored!=null) foreach(string item in stored) { string host=Normalize(item); if(host!=null && Array.IndexOf(Hosts,host)<0 && !list.Contains(host) && list.Count<MaxCustom) list.Add(host); }
      return list.ToArray();
     }
    } catch(Exception) { return new string[0]; }
   }
  }
  // Groups the user turned off: their sites stay out of the list GoodbyeDPI gets. Kept in HKLM like the added sites,
  // so only the service changes it; unknown ids are ignored when read.
  internal static string[] Off {
   get {
    try {
     using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(SettingsKey)) {
      var stored=key==null?null:key.GetValue("SitesOff") as string[]; var list=new System.Collections.Generic.List<string>();
      if(stored!=null) foreach(var group in Groups) if(Array.IndexOf(stored,group.Id)>=0) list.Add(group.Id);
      return list.ToArray();
     }
    } catch(Exception) { return new string[0]; }
   }
  }
  internal static bool IsOn(string id) { return Array.IndexOf(Off,id)<0; }
  internal static void SetGroup(string id,bool on) {
   bool known=false; foreach(var group in Groups) if(group.Id==id) known=true;
   if(!known) throw new ArgumentException(L.T("Bilinmeyen hizmet isteği."));
   var list=new System.Collections.Generic.List<string>(Off); list.Remove(id); if(!on) list.Add(id);
   using(var key=Microsoft.Win32.Registry.LocalMachine.CreateSubKey(SettingsKey)) key.SetValue("SitesOff",list.ToArray(),Microsoft.Win32.RegistryValueKind.MultiString);
  }
  // What GoodbyeDPI works on: the ready sites of the groups that are on, and the sites the user added.
  internal static string[] All { get {
   var off=Off; var list=new System.Collections.Generic.List<string>();
   foreach(var group in Groups) if(Array.IndexOf(off,group.Id)<0) foreach(var service in group.Services) list.AddRange(service.Hosts);
   list.AddRange(Custom); return list.ToArray();
  } }
  // Accepts what people paste ("https://www.site.com/path") and returns the bare host name, or null when it is not one.
  // Only letters, digits, dots and dashes get through, so nothing else can reach the list file or the command line.
  internal static string Normalize(string input) {
   if(input==null) return null;
   string host=input.Trim().Replace('\u0130','I').ToLowerInvariant(); // a Turkish keyboard with Caps Lock types İ
   // Only a scheme in front is dropped, not one inside "site.com/login?next=https://other.com".
   int scheme=host.IndexOf("://",StringComparison.Ordinal); if(scheme>=0 && host.IndexOfAny(new[]{'/','?','#'})>scheme) host=host.Substring(scheme+3);
   int cut=host.IndexOfAny(new[]{'/','?','#',':'}); if(cut>=0) host=host.Substring(0,cut);
   if(host.StartsWith("www.",StringComparison.Ordinal)) host=host.Substring(4);
   host=host.TrimEnd('.');
   if(host.Length<4 || host.Length>100) return null;
   return System.Text.RegularExpressions.Regex.IsMatch(host,@"^(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+(?:[a-z]{2,63}|xn--[a-z0-9-]{1,59})$")?host:null;
  }
  // Why a site of the ready list cannot be added: its group is off, and turning it on is what brings it back. Null for any other site.
  internal static string OffGroupProblem(string host) {
   foreach(var group in Groups) foreach(var service in group.Services) if(Array.IndexOf(service.Hosts,host)>=0 && !IsOn(group.Id)) return L.T("Bu site kapalı bir grupta. Şu grubu aç: ")+group.Title;
   return null;
  }
  internal static void Add(string input) {
   string host=Normalize(input); if(host==null) throw new ArgumentException(L.T("Bu bir site adresi gibi görünmüyor."));
   if(Array.IndexOf(Hosts,host)>=0) return;
   var list=new System.Collections.Generic.List<string>(Custom); if(list.Contains(host)) return;
   if(list.Count>=MaxCustom) throw new InvalidOperationException(L.T("En fazla 50 site ekleyebilirsin."));
   list.Add(host); Save(list.ToArray());
  }
  internal static void Remove(string input) { string host=Normalize(input); var list=new System.Collections.Generic.List<string>(Custom); if(host!=null && list.Remove(host)) Save(list.ToArray()); }
  static void Save(string[] list) { using(var key=Microsoft.Win32.Registry.LocalMachine.CreateSubKey(SettingsKey)) key.SetValue("Sites",list,Microsoft.Win32.RegistryValueKind.MultiString); }
  internal static string PathName { get { return Path.Combine(Program.InstallDir,FileName); } }
  internal static string EngineArgs(int profile,string args) {
   if(!Uses(profile) || !Wanted) return args;
   if(File.Exists(PathName) && (File.GetAttributes(PathName)&FileAttributes.ReparsePoint)!=0) throw new IOException(L.T("Site listesi bağlantı noktası olamaz."));
   File.WriteAllText(PathName,String.Join("\n",All)+"\n",new UTF8Encoding(false));
   return args+" --blacklist \""+PathName+"\"";
  }
 }
 // Requests a signed-in user may send without admin rights (the installer grants start, stop and user-defined control).
 // The service applies them itself, so users never get the right to change the service configuration.
 static class EngineRequest {
  internal const int ProfileBase=128, AutoOn=150, AutoOff=151, QuicOn=152, QuicOff=153, DnsBase=170, SitesOn=157, SitesOff=158, Pause5=160, Pause15=161;
  internal const string SetProfile="--set-profile", SetStart="--set-start", SetQuic="--set-quic", SetDns="--set-dns", SetSites="--set-sites", AddSite="--add-site", RemoveSite="--remove-site", GroupOn="--group-on", GroupOff="--group-off", Break="--break";
  // Applies a configuration request as the service. Only these fixed changes are possible.
  internal static void Apply(string name,string value) {
   int profile;
   if(name==SetProfile && Int32.TryParse(value,out profile) && profile>=0 && profile<Program.Args.Length) Program.Configure(profile);
   else if(name==SetStart && (value=="auto" || value=="demand")) Program.Sc("config GoodbyeDPI start= "+value);
   else if(name==SetQuic && (value=="on" || value=="off")) QuicBlock.Wanted=value=="on";
   else if(name==SetSites && (value=="on" || value=="off")) SiteList.Wanted=value=="on";
   else if(name==AddSite) SiteList.Add(value);
   else if(name==RemoveSite) SiteList.Remove(value);
   else if(name==GroupOn || name==GroupOff) SiteList.SetGroup(value,name==GroupOn);
   else if(name==SetDns && Int32.TryParse(value,out profile) && profile>=0 && profile<DnsChoice.Names.Length) DnsChoice.Selected=profile;
   else throw new ArgumentException(L.T("Bilinmeyen hizmet isteği."));
  }
 }
 // Runs start, stop, profile and startup requests as the signed-in user, without a UAC prompt.
 static class UserServiceControl {
  static readonly TimeSpan Wait=TimeSpan.FromSeconds(20);
  static readonly object operation=new object();
  // False when Windows refuses (a service installed before users were given these rights); the caller then asks for admin rights.
  internal static bool TryRun(string action,int profile) {
   try { lock(operation) Run(action,profile); return true; }
   catch(InvalidOperationException ex) { var native=ex.InnerException as Win32Exception; if(native!=null && native.NativeErrorCode==5) return false; throw; }
  }
  static void Run(string action,int profile) {
   using(var service=new ServiceController(Program.ServiceName)) {
    WaitUntilStable(service);
    if(action=="start") { if(service.Status==ServiceControllerStatus.Running && EngineConsole.PauseUntil()!=null) StopAndWait(service); Program.Start(); }
    else if(action=="stop") StopAndWait(service);
    else if(action=="pause5" || action=="pause15") {
     if(service.Status!=ServiceControllerStatus.Running) throw new InvalidOperationException(L.T("Mola vermek için önce GoodbyeDPI'ı başlat."));
     service.ExecuteCommand(action=="pause5"?EngineRequest.Pause5:EngineRequest.Pause15);
     var deadline=DateTime.UtcNow+Wait;
     while(EngineConsole.PauseUntil()==null && DateTime.UtcNow<deadline) Thread.Sleep(200);
     if(EngineConsole.PauseUntil()==null) throw new InvalidOperationException(L.T("Mola başlayamadı. Kurulum dosyasıyla uygulamayı güncellemeyi dene."));
    }
    else if(action=="restart") { StopAndWait(service); Program.Start(); }
    else if(action=="profile") {
     if(profile<0 || profile>=Program.Args.Length) throw new ArgumentOutOfRangeException("profile");
     bool wasRunning=service.Status==ServiceControllerStatus.Running;
     if(Program.Profile()==profile && (!wasRunning || EngineConsole.IsRunning(profile))) return;
     Request(service,EngineRequest.ProfileBase+profile,new[]{EngineRequest.SetProfile,profile.ToString()},delegate { return Program.Profile()==profile && (!wasRunning || EngineConsole.IsRunning(profile)); });
    } else if(action=="quic-on" || action=="quic-off") {
     bool on=action=="quic-on";
     Request(service,on?EngineRequest.QuicOn:EngineRequest.QuicOff,new[]{EngineRequest.SetQuic,on?"on":"off"},delegate { return QuicBlock.Wanted==on; });
    } else if(action=="dns") {
     // The profile argument carries the DNS choice here.
     if(profile<0 || profile>=DnsChoice.Names.Length) throw new ArgumentOutOfRangeException("profile");
     if(DnsChoice.Selected==profile) return;
     Request(service,EngineRequest.DnsBase+profile,new[]{EngineRequest.SetDns,profile.ToString()},delegate { return DnsChoice.Selected==profile; });
    } else if(action=="sites-on" || action=="sites-off") {
     bool on=action=="sites-on";
     if(SiteList.Wanted==on) return;
     Request(service,on?EngineRequest.SitesOn:EngineRequest.SitesOff,new[]{EngineRequest.SetSites,on?"on":"off"},delegate { return SiteList.Wanted==on; });
    } else if(action=="auto-on" || action=="auto-off") {
     bool auto=action=="auto-on";
     Request(service,auto?EngineRequest.AutoOn:EngineRequest.AutoOff,new[]{EngineRequest.SetStart,auto?"auto":"demand"},delegate { return StartsWithWindows()==auto; });
    } else throw new ArgumentException(L.T("Bilinmeyen işlem."));
   }
  }
  // Adds or removes a site. A running service only takes numbered commands, so the host name travels as a start
  // argument: GoodbyeDPI stops for a moment, the service saves the checked name and stops, then GoodbyeDPI starts again.
  internal static bool TryEditSite(bool add,string input) {
   string host=SiteList.Normalize(input); if(host==null) throw new ArgumentException(L.T("Bu bir site adresi gibi görünmüyor."));
   try { lock(operation) EditSite(add,host); return true; }
   catch(InvalidOperationException ex) { var native=ex.InnerException as Win32Exception; if(native!=null && native.NativeErrorCode==5) return false; throw; }
  }
  static void EditSite(bool add,string host) {
   Func<bool> applied=delegate { return Array.IndexOf(SiteList.All,host)>=0==add; };
   if(applied()) return;
   string problem=add?SiteList.OffGroupProblem(host):null; if(problem!=null) throw new InvalidOperationException(problem);
   if(add && SiteList.Custom.Length>=SiteList.MaxCustom) throw new InvalidOperationException(L.T("En fazla 50 site ekleyebilirsin."));
   ChangeList(add?EngineRequest.AddSite:EngineRequest.RemoveSite,host,applied);
  }
  // Turns a group of the ready list on or off, the same way a site is added: the group id travels as a start argument.
  internal static bool TrySetGroup(string id,bool on) {
   try { lock(operation) SetGroup(id,on); return true; }
   catch(InvalidOperationException ex) { var native=ex.InnerException as Win32Exception; if(native!=null && native.NativeErrorCode==5) return false; throw; }
  }
  static void SetGroup(string id,bool on) {
   Func<bool> applied=delegate { return SiteList.IsOn(id)==on; };
   if(applied()) return;
   ChangeList(on?EngineRequest.GroupOn:EngineRequest.GroupOff,id,applied);
  }
  static void ChangeList(string request,string value,Func<bool> applied) {
   using(var service=new ServiceController(Program.ServiceName)) {
    WaitUntilStable(service);
    bool wasRunning=service.Status==ServiceControllerStatus.Running;
    DateTime? pause=wasRunning?EngineConsole.PauseUntil():null;
    if(wasRunning) StopAndWait(service);
    Program.WaitForServiceHostExit(); service.Start(new[]{request,value});
    var deadline=DateTime.UtcNow+Wait;
    while(!applied() && DateTime.UtcNow<deadline) Thread.Sleep(200);
    service.WaitForStatus(ServiceControllerStatus.Stopped,Wait);
    // On a break the service comes back still on it, for the time that is left.
    if(pause.HasValue && pause.Value>DateTime.UtcNow) { Program.WaitForServiceHostExit(); service.Start(new[]{EngineRequest.Break,pause.Value.Ticks.ToString()}); service.WaitForStatus(ServiceControllerStatus.Running,Wait); }
    else if(wasRunning) Program.Start();
    if(!applied()) throw new InvalidOperationException(L.T("Site listesi güncellenemedi. Kurulum dosyasıyla uygulamayı güncellemeyi dene."));
   }
  }
  static void StopAndWait(ServiceController service) {
   WaitUntilStable(service);
   if(service.Status==ServiceControllerStatus.Stopped) return;
   if(service.Status!=ServiceControllerStatus.StopPending) service.Stop();
   service.WaitForStatus(ServiceControllerStatus.Stopped,Wait);
  }
  internal static ServiceControllerStatus StableTarget(ServiceControllerStatus state) {
   return state==ServiceControllerStatus.StartPending?ServiceControllerStatus.Running:state==ServiceControllerStatus.StopPending?ServiceControllerStatus.Stopped:state;
  }
  static void WaitUntilStable(ServiceController service) {
   service.Refresh(); var target=StableTarget(service.Status);
   if(target!=service.Status) service.WaitForStatus(target,Wait);
   service.Refresh();
  }
  // A running service applies the request itself; a stopped one is started only to apply it and stops again.
  static void Request(ServiceController service,int command,string[] startArguments,Func<bool> applied) {
   WaitUntilStable(service);
   DateTime requested=DateTime.UtcNow;
   bool running=service.Status==ServiceControllerStatus.Running;
   if(running) service.ExecuteCommand(command);
   else { Program.WaitForServiceHostExit(); service.Start(startArguments); }
   var deadline=DateTime.UtcNow+Wait;
   while(!applied() && DateTime.UtcNow<deadline) {
    if(startArguments[0]==EngineRequest.SetProfile) { string error=EngineConsole.RequestError(Int32.Parse(startArguments[1]),requested); if(error!=null) throw new InvalidOperationException(error); }
    service.Refresh();
    if(running && service.Status==ServiceControllerStatus.Stopped) throw new InvalidOperationException(L.T("Profil geçişinde motor durdu. Yeniden başlatıp tekrar dene."));
    Thread.Sleep(200);
   }
   if(!applied()) throw new InvalidOperationException(L.T("GoodbyeDPI hizmeti isteği uygulamadı. Kurulum dosyasıyla güncellemeyi dene."));
   service.WaitForStatus(running?ServiceControllerStatus.Running:ServiceControllerStatus.Stopped,Wait);
  }
  static bool StartsWithWindows() { using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\GoodbyeDPI")) return key!=null && Convert.ToInt32(key.GetValue("Start",3))==2; }
 }
 sealed class EngineService : ServiceBase {
  int profile; readonly object sync=new object();
  NativeConsoleSession session; System.Threading.Timer capture;
  string last=""; bool stopping; string output=""; DateTime? pauseUntil;
  internal EngineService(int selected) { profile=selected; ServiceName=Program.ServiceName; CanStop=true; CanShutdown=true; AutoLog=false; }
  protected override void OnStart(string[] arguments) {
   if(profile<0 || profile>=Program.Args.Length) throw new ArgumentOutOfRangeException("profile");
   if(!String.Equals(Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\'),Program.InstallDir,StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException(L.T("Hizmet kurulum klasöründen çalışmalıdır."));
   // A start with a request only changes the configuration while GoodbyeDPI stays off, then the service stops again.
   if(arguments!=null && arguments.Length==2 && arguments[0]==EngineRequest.Break) {
    var until=BreakEnd(arguments[1],DateTime.UtcNow);
    if(until==null) { StartEngine(); return; }
    lock(sync) { EngineConsole.Write(EngineConsole.Encode(profile,"paused",0,until.Value.Ticks.ToString())); pauseUntil=until; capture=new System.Threading.Timer(delegate { Tick(); },null,500,500); }
    return;
   }
   if(arguments!=null && arguments.Length==2) {
    EngineRequest.Apply(arguments[0],arguments[1]); stopping=true;
    new Thread(delegate() { Thread.Sleep(200); Stop(); }) { IsBackground=true }.Start();
    return;
   }
   StartEngine();
  }
  // When a break carried over a restart ends; null when it is over, not a time, or longer than a break can be.
  internal static DateTime? BreakEnd(string value,DateTime now) {
   long ticks; if(!Int64.TryParse(value,out ticks) || ticks<=now.Ticks || ticks>now.AddMinutes(15).Ticks) return null;
   return new DateTime(ticks,DateTimeKind.Utc);
  }
  void StartEngine() {
   try {
    Program.ValidateEngine(profile); Program.CheckOtherEngines();
    last=""; output="";
    EngineConsole.Write(EngineConsole.Encode(profile,"starting",0,""));
    session=new NativeConsoleSession(); session.Start(Program.EngineFor(profile),SiteList.EngineArgs(profile,DnsChoice.EngineArgs(profile)));
    if(session.Child.WaitForExit(800)) throw new InvalidOperationException(L.T("GoodbyeDPI başlatılamadı: ").Replace("GoodbyeDPI",Program.MotorName(profile))+session.Read());
    NativeConsoleSession.FlushDns();
    Capture(); capture=new System.Threading.Timer(delegate { Tick(); },null,500,500);
    QuicBlock.Apply();
   } catch { if(session!=null) session.Dispose(); session=null; throw; }
  }
  protected override void OnCustomCommand(int command) {
   try {
    if(command==EngineRequest.Pause5 || command==EngineRequest.Pause15) {
     lock(sync) {
      if(stopping) return;
      if(session!=null) { session.Dispose(); session=null; }
      pauseUntil=DateTime.UtcNow.AddMinutes(command==EngineRequest.Pause5?5:15);
      EngineConsole.Write(EngineConsole.Encode(profile,"paused",0,pauseUntil.Value.Ticks.ToString()));
      QuicBlock.Disable(); NativeConsoleSession.FlushDns();
     }
     return;
    }
    if(command==EngineRequest.AutoOn || command==EngineRequest.AutoOff) { EngineRequest.Apply(EngineRequest.SetStart,command==EngineRequest.AutoOn?"auto":"demand"); return; }
    if(command==EngineRequest.QuicOn || command==EngineRequest.QuicOff) {
     EngineRequest.Apply(EngineRequest.SetQuic,command==EngineRequest.QuicOn?"on":"off");
     // A paused engine has no rule; it is applied again when the break ends.
     lock(sync) if(!stopping && session!=null) QuicBlock.Apply();
     return;
    }
    int next;
    if(command>=EngineRequest.DnsBase && command<EngineRequest.DnsBase+DnsChoice.Names.Length) {
     EngineRequest.Apply(EngineRequest.SetDns,(command-EngineRequest.DnsBase).ToString());
     // A profile with DNS redirection restarts with the new server; the switch below does that in place.
     lock(sync) if(stopping || session==null || !DnsChoice.Uses(profile)) return;
     next=profile;
    } else if(command==EngineRequest.SitesOn || command==EngineRequest.SitesOff) {
     EngineRequest.Apply(EngineRequest.SetSites,command==EngineRequest.SitesOn?"on":"off");
     // A running GoodbyeDPI profile restarts with or without the list.
     lock(sync) if(stopping || session==null || !SiteList.Uses(profile)) return;
     next=profile;
    } else next=command-EngineRequest.ProfileBase;
    if(next<0 || next>=Program.Args.Length) return;
    lock(sync) {
     if(stopping) return;
     int previous=profile; DateTime? previousPause=pauseUntil;
     try { Program.ValidateEngine(next); }
     catch(Exception ex) { EngineConsole.Reject(next,ex); return; }
     EngineConsole.Write(EngineConsole.Encode(next,"switching",0,""));
     // Switch the engine in place: stop the old one, start it again with the new arguments.
     if(capture!=null) capture.Dispose(); capture=null;
     try {
      if(session!=null) { session.Dispose(); session=null; }
      EngineRequest.Apply(EngineRequest.SetProfile,next.ToString());
      profile=next; last=""; pauseUntil=null; StartEngine();
     } catch(Exception ex) {
      AppInfo.Log("Profil değiştirilemedi: "+ex);
      try {
       if(session!=null) { session.Dispose(); session=null; }
       profile=previous; EngineRequest.Apply(EngineRequest.SetProfile,previous.ToString()); pauseUntil=previousPause;
       if(previousPause.HasValue) { EngineConsole.Write(EngineConsole.Encode(profile,"paused",0,previousPause.Value.Ticks.ToString())); capture=new System.Threading.Timer(delegate { Tick(); },null,500,500); }
       else StartEngine();
       EngineConsole.Reject(next,new InvalidOperationException(L.T("Yeni motor başlatılamadı; önceki ayarlarına döndük.")+" "+ex.Message));
      } catch(Exception rollback) { EngineConsole.Reject(next,new AggregateException(ex,rollback)); ExitCode=1; new Thread(delegate() { Stop(); }) { IsBackground=true }.Start(); }
     }
    }
   } catch(Exception ex) { AppInfo.Log("Hizmet isteği: "+ex); }
  }
  void Capture() {
   string current=session.Read(); if(!String.IsNullOrWhiteSpace(current)) output=current;
   string frame=EngineConsole.Encode(profile,session.Child.HasExited?"exited":"running",session.Child.Id,output);
   if(frame!=last) { EngineConsole.Write(frame); last=frame; }
  }
  void Tick() {
   bool exited=false;
   lock(sync) {
    if(stopping) return;
    try {
     if(pauseUntil.HasValue) {
      if(DateTime.UtcNow<pauseUntil.Value) return;
      pauseUntil=null; if(capture!=null) capture.Dispose(); capture=null;
      StartEngine(); return;
     }
     Capture(); exited=session.Child.HasExited;
    } catch(Exception ex) { AppInfo.Log("Motor konsolu: "+ex); if(session==null) exited=true; }
   }
   if(exited) { ExitCode=1; Stop(); }
  }
  protected override void OnStop() {
   lock(sync) {
    if(stopping) return; stopping=true; if(capture!=null) capture.Dispose();
    try { if(session!=null) { session.Stop(); Capture(); } pauseUntil=null; EngineConsole.Write(EngineConsole.Encode(profile,"stopped",0,output)); }
    finally { if(session!=null) session.Dispose(); QuicBlock.Disable(); }
   }
  }
  protected override void OnShutdown() { OnStop(); }
 }
}
