$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
# Compile the actual search and service implementations against fake engine dependencies.
# No Windows service, network request or installed application is changed.
$service=[IO.File]::ReadAllText((Join-Path $root 'src\EngineService.cs'))
$clientStart=$service.IndexOf(' static class UserServiceControl')
$client=$service.Substring($clientStart,$service.IndexOf(' sealed class EngineService : ServiceBase')-$clientStart)
$service=$service.Substring($service.IndexOf(' sealed class EngineService : ServiceBase'))
$search=[IO.File]::ReadAllText((Join-Path $root 'src\ProfileSearch.cs'))
$fakes=@'
using System;
using System.IO;
using System.Threading;
using System.Reflection;
using System.ServiceProcess;
using System.Diagnostics;
using System.ComponentModel;
using System.Collections.Generic;
namespace GoodbyeTray {
 static class Program {
  internal static string[] Args={"a","b","c","d","e","f","g"};
  internal static string ServiceName="TestOnly",Engine="fake";
  internal const int ProfileCount=7;
  internal static string EngineFor(int p) { return "fake"; }
  internal static string MotorName(int p) { return "GoodbyeDPI"; }
  internal static void ValidateEngine(int p) {}
  internal static void CheckOtherEngines() {}
  internal static string InstallDir=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
  internal static int Selected=0;
  internal static int Profile() { return Selected; }
  internal static void Start() { ServiceController.Current=ServiceControllerStatus.Running; }
  internal static void WaitForServiceHostExit() {}
 }
 static class L { internal static string T(string s) { return s; } }
 static class AppInfo { internal static void Log(string s) {} }
 static class QuicBlock { internal static bool Wanted=true; internal static int Applied, Disabled; internal static void Apply() { Applied++; } internal static void Disable() { Disabled++; } }
 static class DnsChoice {
  internal static readonly string[] Names={"Yandex","AdGuard","AdGuard filtresiz"};
  internal static int Selected;
  internal static bool Uses(int p) { return p==0; }
  internal static string EngineArgs(int p) { return Program.Args[p]+(Uses(p)?"#dns"+Selected:""); }
 }
 static class SiteList {
  internal static bool Wanted;
  internal static bool Uses(int p) { return p<Program.ProfileCount; }
  internal static string EngineArgs(int p,string args) { return args+(Wanted && Uses(p)?"#sites":""); }
  internal const int MaxCustom=50; internal static string[] Custom=new string[0]; internal static string[] All { get { return Custom; } }
  internal static string Normalize(string s) { return s; } internal static void Add(string s) {} internal static void Remove(string s) {} internal static bool IsOn(string id) { return true; } internal static string OffGroupProblem(string s) { return null; }
 }
 static class EngineRequest {
  internal const int ProfileBase=128, AutoOn=150, AutoOff=151, QuicOn=152, QuicOff=153, DnsBase=170, SitesOn=157, SitesOff=158, Pause5=160, Pause15=161;
  internal const string SetStart="start",SetProfile="profile",SetQuic="quic",SetDns="dns",SetSites="sites",AddSite="add-site",RemoveSite="remove-site",GroupOn="group-on",GroupOff="group-off",Break="break";
  internal static void Apply(string name,string value) { if(name==SetProfile) Program.Selected=Int32.Parse(value); if(name==SetDns) DnsChoice.Selected=Int32.Parse(value); if(name==SetSites) SiteList.Wanted=value=="on"; }
 }
 static class EngineConsole {
  internal static string Last,Error;
  internal static void Reject(int p,Exception ex) { Error=ex.Message; }
  internal static string RequestError(int p,DateTime since) { return null; }
  internal static int ReadyAfter,Checks;
  internal static bool IsRunning(int p) { Checks++; return --ReadyAfter<=0 && p==Program.Selected; }
  internal static DateTime? PauseUntil() { return null; }
  internal static string Encode(int p,string state,int pid,string output) { return state+"|"+output; }
  internal static void Write(string s) { Last=s; }
 }
 sealed class ServiceController : IDisposable {
  internal static ServiceControllerStatus Current=ServiceControllerStatus.Running;
  internal static int Requests;
  internal ServiceController(string name) {}
  internal ServiceControllerStatus Status { get { return Current; } }
  internal void Refresh() {}
  internal void WaitForStatus(ServiceControllerStatus desired,TimeSpan timeout) {
   if(Current==ServiceControllerStatus.StartPending && desired!=ServiceControllerStatus.Running) throw new Exception("StartPending incorrectly waits for stop");
   Current=desired;
  }
  internal void ExecuteCommand(int command) { Requests++; Program.Selected=command-EngineRequest.ProfileBase; EngineConsole.ReadyAfter=4; }
  internal void Start(string[] args) { Program.Selected=Int32.Parse(args[1]); Current=ServiceControllerStatus.Stopped; }
  internal void Stop() { Current=ServiceControllerStatus.Stopped; }
  public void Dispose() {}
 }
 sealed class FakeChild { internal bool HasExited; internal int Id=1; internal bool WaitForExit(int ms) { return false; } }
 sealed class NativeConsoleSession : IDisposable {
  internal static int Starts,Stops;
  internal static string FailArgument,LastEngine,LastArgs;
  internal FakeChild Child=new FakeChild();
  internal void Start(string exe,string args) { Starts++; LastEngine=exe; LastArgs=args; if(args==FailArgument) throw new IOException("simulated engine failure"); }
  internal void Stop() { Child.HasExited=true; }
  public void Dispose() { Stops++; Child.HasExited=true; }
  internal string Read() { return "engine output"; }
  internal static void FlushDns() {}
 }
 public static class ConnectionToolsTests {
  static void Check(bool condition,string message) { if(!condition) throw new Exception(message); }
  public static void Run() {
   ServiceController.Current=ServiceControllerStatus.StartPending; Program.Selected=0;
   UserServiceControl.TryRun("profile",3);
   Check(Program.Selected==3 && EngineConsole.Checks>=4 && EngineConsole.ReadyAfter<=0,"wait for live engine acknowledgement, not only saved profile");
   int requests=ServiceController.Requests;
   UserServiceControl.TryRun("profile",3);
   Check(ServiceController.Requests==requests,"same active profile is a no-op");
   int selected=2; bool running=false; int[] scores={1,3,1,0,2,0,0}; int visits=0;
   var result=ProfileSearch.Run(7,2,false,p=>selected=p,on=>running=on,()=>{visits++;return scores[selected];},(n,p)=>{},CancellationToken.None);
   Check(result.Profile==1 && result.Score==3 && visits==7,"best profile selection");
   Check(result.Scores.Count==7 && result.Scores[1]==3 && result.Scores[3]==0,"retain every profile score for results screen");
   Check(selected==2 && !running,"restore stopped state");
   result=ProfileSearch.Run(7,2,true,p=>selected=p,on=>running=on,()=>2,(n,p)=>{},CancellationToken.None);
   Check(result.Profile==2 && selected==2 && running,"tie keeps original and restores running state");
   result=ProfileSearch.Run(7,2,false,p=>selected=p,on=>running=on,()=>-1,(n,p)=>{},CancellationToken.None);
   Check(result.Profile==-1,"offline control must not recommend");
   using(var cancel=new CancellationTokenSource()) {
    bool cancelled=false;
    try { ProfileSearch.Run(7,2,true,p=>selected=p,on=>running=on,()=>{cancel.Cancel();return 3;},(n,p)=>{},cancel.Token); }
    catch(OperationCanceledException) { cancelled=true; }
    Check(cancelled && selected==2 && running,"cancellation rollback");
   }
   bool failed=false;
   try { ProfileSearch.Run(7,2,false,p=>selected=p,on=>running=on,()=>{throw new IOException("probe failed");},(n,p)=>{},CancellationToken.None); }
   catch(IOException) { failed=true; }
   Check(failed && selected==2 && !running,"failure rollback");
   bool restoring=false,restoredPower=false; AggregateException recovery=null;
   try { ProfileSearch.Run(7,2,false,p=>{if(restoring)throw new IOException("restore failed");},on=>{if(restoring)restoredPower=true;},()=>{throw new IOException("original probe failure");},(n,p)=>{if(n==0)restoring=true;},CancellationToken.None); }
   catch(AggregateException ex) { recovery=ex; }
   Check(recovery!=null && recovery.InnerExceptions.Count==2 && recovery.InnerExceptions[0].Message=="original probe failure" && restoredPower,"preserve original failure and attempt power restoration");
   var visited=new List<int>();
   result=ProfileSearch.Run(7,2,true,p=>selected=p,on=>running=on,()=>{visited.Add(selected);return selected==5?3:1;},(n,p)=>{},CancellationToken.None,null,new[]{4,5,6});
   Check(visited.Count==3 && visited[0]==4 && visited[2]==6 && result.Profile==5 && selected==2 && running,"given candidates only, restore original profile");
   var type=typeof(EngineService); var flags=BindingFlags.Instance|BindingFlags.NonPublic;
   using(var engine=new EngineService(0)) {
    Action<string,object[]> call=(name,args)=>type.GetMethod(name,flags).Invoke(engine,args);
    // Avoid SCM and start the fake engine directly.
    call("StartEngine",null);
    call("OnCustomCommand",new object[]{133});
    Check(Program.Selected==5 && NativeConsoleSession.LastArgs=="f","switch to another profile");
    NativeConsoleSession.FailArgument="g";
    call("OnCustomCommand",new object[]{134});
    Check(Program.Selected==5 && (int)type.GetField("profile",flags).GetValue(engine)==5 && EngineConsole.Error!=null && EngineConsole.Last.StartsWith("running|"),"failed switch restores previous running profile");
    NativeConsoleSession.FailArgument=null;
    call("OnCustomCommand",new object[]{128});
    Check(Program.Selected==0 && NativeConsoleSession.LastArgs.StartsWith("a"),"switch back to the first profile");
    int before=NativeConsoleSession.Starts;
    call("OnCustomCommand",new object[]{171});
    Check(DnsChoice.Selected==1 && NativeConsoleSession.Starts==before+1 && NativeConsoleSession.LastArgs=="a#dns1" && EngineConsole.Last.StartsWith("running|"),"DNS change restarts a DNS profile with the new server");
    call("OnCustomCommand",new object[]{129}); before=NativeConsoleSession.Starts;
    call("OnCustomCommand",new object[]{172});
    Check(DnsChoice.Selected==2 && NativeConsoleSession.Starts==before,"DNS change leaves a profile without DNS running");
    call("OnCustomCommand",new object[]{128});
    Check(NativeConsoleSession.LastArgs=="a#dns2","next start uses the saved DNS server");
    before=NativeConsoleSession.Starts;
    call("OnCustomCommand",new object[]{157});
    Check(SiteList.Wanted && NativeConsoleSession.Starts==before+1 && NativeConsoleSession.LastArgs=="a#dns2#sites" && EngineConsole.Last.StartsWith("running|"),"site list restarts GoodbyeDPI with the list");
    call("OnCustomCommand",new object[]{158});
    Check(!SiteList.Wanted && NativeConsoleSession.LastArgs=="a#dns2","turning the site list off restarts without it");
    call("OnCustomCommand",new object[]{160});
    var until=(DateTime?)type.GetField("pauseUntil",flags).GetValue(engine);
    Check(until.HasValue && (until.Value-DateTime.UtcNow).TotalMinutes>4.9,"five minute deadline");
    Check(type.GetField("session",flags).GetValue(engine)==null && EngineConsole.Last.StartsWith("paused|"),"pause stops engine and publishes status");
    int starts=NativeConsoleSession.Starts;
    call("Tick",null); Check(NativeConsoleSession.Starts==starts,"does not resume early");
    type.GetField("pauseUntil",flags).SetValue(engine,DateTime.UtcNow.AddSeconds(-1));
    call("Tick",null); Check(NativeConsoleSession.Starts==starts+1 && EngineConsole.Last.StartsWith("running|"),"deadline resumes engine");
    call("OnCustomCommand",new object[]{161});
    until=(DateTime?)type.GetField("pauseUntil",flags).GetValue(engine);
    Check(until.HasValue && (until.Value-DateTime.UtcNow).TotalMinutes>14.9,"fifteen minute deadline");
    call("OnStop",null); starts=NativeConsoleSession.Starts;
    call("Tick",null);
    Check(NativeConsoleSession.Starts==starts && EngineConsole.Last.StartsWith("stopped|"),"manual stop cancels automatic resume");
   }
   // A site change during a break restarts the service with the time that is left; a break that is over just starts the engine.
   using(var engine=new EngineService(0)) {
    int starts=NativeConsoleSession.Starts; var end=DateTime.UtcNow.AddMinutes(3);
    type.GetMethod("OnStart",flags).Invoke(engine,new object[]{new[]{EngineRequest.Break,end.Ticks.ToString()}});
    Check((DateTime?)type.GetField("pauseUntil",flags).GetValue(engine)==end && NativeConsoleSession.Starts==starts && EngineConsole.Last.StartsWith("paused|"),"break carried over a restart");
    type.GetMethod("OnStop",flags).Invoke(engine,null);
   }
   using(var engine=new EngineService(0)) {
    int starts=NativeConsoleSession.Starts;
    type.GetMethod("OnStart",flags).Invoke(engine,new object[]{new[]{EngineRequest.Break,DateTime.UtcNow.AddSeconds(-1).Ticks.ToString()}});
    Check(NativeConsoleSession.Starts==starts+1 && EngineConsole.Last.StartsWith("running|"),"finished break starts the engine");
    type.GetMethod("OnStop",flags).Invoke(engine,null);
   }
  }
 }
}
'@
# The service class includes its namespace closing brace.
$unit=$fakes+"`nnamespace GoodbyeTray {`n"+$client+$service
# Compile together so internal search members remain accessible to the harness.
$searchBody=$search.Substring($search.IndexOf('namespace GoodbyeTray'))
Add-Type -TypeDefinition ($unit+"`n"+$searchBody) -ReferencedAssemblies @('System.dll','System.Core.dll','System.ServiceProcess.dll')
[GoodbyeTray.ConnectionToolsTests]::Run()
$assembly=[Reflection.Assembly]::LoadFile((Join-Path $root 'build\app\GoodbyeDPI.Tray.exe'))
$stable=$assembly.GetType('GoodbyeTray.UserServiceControl').GetMethod('StableTarget',[Reflection.BindingFlags]'NonPublic,Static')
foreach($pair in @(@('StartPending','Running'),@('StopPending','Stopped'),@('Running','Running'),@('Stopped','Stopped'))) {
 $actual=$stable.Invoke($null,[object[]]@([ServiceProcess.ServiceControllerStatus]$pair[0]))
 if($actual.ToString() -ne $pair[1]) { throw "Wrong transition target: $($pair[0]) -> $actual" }
}
$dns=$assembly.GetType('GoodbyeTray.DnsChoice'); $static=[Reflection.BindingFlags]'NonPublic,Static'
$uses=$dns.GetMethod('Uses',$static); $engineArgs=$dns.GetMethod('EngineArgs',$static)
$real=$assembly.GetType('GoodbyeTray.Program').GetField('Args',$static).GetValue($null)
foreach($p in 0..6) { $expected=$real[$p].EndsWith(' --dns-addr 77.88.8.8 --dns-port 1253 --dnsv6-addr 2a02:6b8::feed:0ff --dnsv6-port 1253'); if($uses.Invoke($null,@($p)) -ne $expected) { throw "DNS profile detection wrong: $p" } }
$argsField=$dns.GetField('Arguments',$static).GetValue($null)
if($argsField.Count -ne 6 -or $argsField[1] -notmatch '94\.140\.14\.14 --dns-port 5353' -or $argsField[2] -notmatch '94\.140\.14\.140 --dns-port 5353' -or $argsField[3] -notmatch '9\.9\.9\.9 --dns-port 9953' -or $argsField[4] -notmatch '208\.67\.222\.222 --dns-port 5353' -or $argsField[5] -notmatch '185\.228\.168\.9 --dns-port 5353') { throw 'DNS arguments wrong' }
$request=$assembly.GetType('GoodbyeTray.EngineRequest'); $base=$request.GetField('DnsBase',$static).GetValue($null)
$used=@(150,151,152,153,157,158,160,161) | Where-Object { $_ -ge $base -and $_ -lt $base+6 }
if($used) { throw "DNS commands overlap other service commands: $used" }
if($engineArgs.Invoke($null,@(1)) -ne $real[1]) { throw 'Profile without DNS must keep its arguments' }
if($dns.GetField('Default',$static).GetValue($null) -ne 2 -or $dns.GetField('Names',$static).GetValue($null)[2] -notlike 'AdGuard*filtresiz') { throw 'Default DNS must be unfiltered AdGuard (Yandex breaks Roblox images)' }
Write-Output 'PASS: Profile ranking, ties, offline results, cancellation/failure rollback; 5/15 minute pause, deadline resume and manual stop cancellation. Fake engine only.'
