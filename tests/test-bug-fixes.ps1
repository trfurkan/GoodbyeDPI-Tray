$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$root=Split-Path $PSScriptRoot -Parent
# Nothing is installed, started or fetched: the classes are called directly and no window is shown.
$assembly=[Reflection.Assembly]::LoadFile((Join-Path $root 'build\app\GoodbyeDPI.Tray.exe'))
$static=[Reflection.BindingFlags]'NonPublic,Public,Static'; $instance=[Reflection.BindingFlags]'NonPublic,Public,Instance'
function Get-AppType($name) { $assembly.GetType("GoodbyeTray.$name",$true) }
(Get-AppType 'L').GetProperty('Current',$static).SetValue($null,'tr')
function Assert-Same($what,$actual,$expected) { if("$actual" -cne "$expected") { throw "${what}: '$actual' ('$expected' bekleniyordu)" } }

$list=Get-AppType 'SiteList'; $normalize=$list.GetMethod('Normalize',$static)
$bigI=[string][char]0x130
foreach($case in @(@('site.com/login?next=https://other.com','site.com'),@('site.com/?r=http://evil.org/x','site.com'),@('https://www.Site.com/yol','site.com'),@('http://site.com:8080','site.com'),@("D${bigI}SCORD.COM",'discord.com'),@("https://${bigI}NSTAGRAM.com/x",'instagram.com'),@('site com',''))) {
 Assert-Same "Adres $($case[0])" $normalize.Invoke($null,[object[]]@([string]$case[0])) $case[1]
}
$groups=$list.GetProperty('Groups',$static); $groups=if($groups){$groups.GetValue($null)}else{$list.GetField('Groups',$static).GetValue($null)}
foreach($group in $groups) {
 $id=$group.GetType().GetField('Id',$instance).GetValue($group); $service=$group.GetType().GetField('Services',$instance).GetValue($group)[0]
 $hostName=$service.GetType().GetField('Hosts',$instance).GetValue($service)[0]
 $problem=$list.GetMethod('OffGroupProblem',$static).Invoke($null,[object[]]@([string]$hostName))
 Assert-Same "Grup $id" ($null -eq $problem) $list.GetMethod('IsOn',$static).Invoke($null,[object[]]@([string]$id))
}
Write-Output 'PASS: Site adresi: sorgudaki adres, buyuk I harfi ve kapali grup.'

$program=Get-AppType 'Program'; $arguments=$program.GetField('Args',$static).GetValue($null); $engine=$program.GetProperty('Engine',$static).GetValue($null)
for($i=0;$i -lt 7;$i++) {
 foreach($line in @($arguments[$i],($arguments[$i] -replace ' --max-payload=1600',''))) {
  Assert-Same "Profil $i" $program.GetMethod('OwnedProfileFromPath',$static).Invoke($null,[object[]]@("`"$engine`" $line")) $i
  Assert-Same "Yabanci profil $i" $program.GetMethod('ForeignProfileFromPath',$static).Invoke($null,[object[]]@("`"C:\eski\goodbyedpi.exe`" $line")) $i
 }
}
Write-Output 'PASS: Eski surumlerin hizmet satirlari dogru profile eslesiyor.'

$buttons=[Windows.Forms.MessageBoxButtons]
foreach($case in @(@($buttons::YesNo,'Button1','Yes'),@($buttons::YesNo,'Button2','No'),@($buttons::OKCancel,'Button1','OK'),@($buttons::YesNoCancel,'Button1','Yes'))) {
 $form=(Get-AppType 'MessageForm').GetConstructors($instance)[0].Invoke([object[]]@($null,'soru','baslik',$case[0],[Windows.Forms.MessageBoxIcon]::None,[Windows.Forms.MessageBoxDefaultButton]$case[1],$null,$null))
 try { $active=$form.ActiveControl; while($active -is [Windows.Forms.ContainerControl] -and $active.ActiveControl) { $active=$active.ActiveControl }; Assert-Same "Enter $($case[0]) $($case[1])" $active.DialogResult $case[2] } finally { $form.Dispose() }
}
Write-Output 'PASS: Onay penceresinde odak varsayilan dugmede.'

$soft=[Activator]::CreateInstance((Get-AppType 'SoftButton'),$true)
$caption=(Get-AppType 'CaptionButton'); $kind=$caption.GetNestedType('Kind',$static); $close=$caption.GetConstructors($instance)[0].Invoke([object[]]@([Enum]::Parse($kind,'Close')))
foreach($button in @($soft,$close)) {
 $script:clicks=0; $button.add_Click({ $script:clicks++ })
 $click=$button.GetType().GetMethod('OnClick',$instance)
 foreach($mouse in 'Right','Middle') { $click.Invoke($button,[object[]]@([Windows.Forms.MouseEventArgs]::new($mouse,1,2,2,0))) | Out-Null }
 Assert-Same "Sag tik $($button.GetType().Name)" $script:clicks 0
 $click.Invoke($button,[object[]]@([Windows.Forms.MouseEventArgs]::new('Left',1,2,2,0))) | Out-Null; $click.Invoke($button,[object[]]@([EventArgs]::Empty)) | Out-Null
 Assert-Same "Sol tik ve klavye $($button.GetType().Name)" $script:clicks 2
 $button.Dispose()
}
Write-Output 'PASS: Yalnizca sol tik ve klavye dugmeye basiyor.'

# A search that matches sites of the closed +18 group shows them without contacting them.
$adult=@($groups | Where-Object { $_.GetType().GetField('Id',$instance).GetValue($_) -eq 'adult' })
$typed=[Array]::CreateInstance((Get-AppType 'SiteGroup'),1); $typed.SetValue($adult[0],0)
$service=$adult[0].GetType().GetField('Services',$instance).GetValue($adult[0])[0]; $name=$service.GetType().GetField('Name',$instance).GetValue($service)
$view=[Activator]::CreateInstance((Get-AppType 'SiteListView'),$true)
try {
 $view.Size=[Drawing.Size]::new(600,400); $view.CreateControl()
 $view.GetType().GetMethod('Load',$instance).Invoke($view,[object[]]@($typed,[string[]]@(),[string[]]@())) | Out-Null
 $view.GetType().GetProperty('Filter',$instance).SetValue($view,[string]$name)
 $bitmap=[Drawing.Bitmap]::new(600,400); try { $view.DrawToBitmap($bitmap,[Drawing.Rectangle]::new(0,0,600,400)) } finally { $bitmap.Dispose() }
 $section=$view.GetType().GetField('sections',$instance).GetValue($view)[0]; $items=$section.GetType().GetField('Items',$instance).GetValue($section)
 $shown=@($items | Where-Object { -not $_.GetType().GetField('Box',$instance).GetValue($_).IsEmpty }).Count
 if($shown -lt 1) { throw 'Arama kapali gruptaki siteyi gostermedi' }
 Assert-Same 'Kapali gruptan simge istegi' $view.GetType().GetField('fetching',$instance).GetValue($view).Count 0
} finally { $view.Dispose() }
Write-Output 'PASS: Arama kapali +18 grubundaki sitelere baglanmiyor.'
if(-not (Get-AppType 'SetupForm').GetField('chosenLocation',$static)) { throw 'Secilen klasor dil degisiminde kayboluyor' }
Write-Output 'PASS: Secilen kurulum klasoru dil degisiminde korunuyor.'

# A custom site is found by its name, not by the words of its "click × to remove" tip.
$view=[Activator]::CreateInstance((Get-AppType 'SiteListView'),$true)
try {
 $view.Size=[Drawing.Size]::new(600,400); $view.CreateControl()
 $view.GetType().GetMethod('Load',$instance).Invoke($view,[object[]]@($typed,[string[]]@('ornek.com'),[string[]]@())) | Out-Null
 $itemType=$view.GetType().GetNestedType('Item',$static); $item=[Activator]::CreateInstance($itemType,$true)
 foreach($pair in @(@('Name','ornek.com'),@('Host','ornek.com'),@('Tip',"Kald$([char]0x131)rmak i$([char]0xE7)in"),@('Removable',$true))) { $itemType.GetField($pair[0],$instance).SetValue($item,$pair[1]) }
 $matches=$view.GetType().GetMethod('Matches',$instance)
 foreach($case in @(@('kald',$false),@('ornek',$true))) { $view.GetType().GetProperty('Filter',$instance).SetValue($view,[string]$case[0]); Assert-Same "Arama $($case[0])" $matches.Invoke($view,[object[]]@($item)) $case[1] }
} finally { $view.Dispose() }
Write-Output 'PASS: Eklenen site ipucu metniyle eslesmiyor.'

# A break carried over a restart of the service: only a time within the next 15 minutes counts.
$breakEnd=(Get-AppType 'EngineService').GetMethod('BreakEnd',$static); $now=[DateTime]::UtcNow
foreach($case in @(@($now.AddMinutes(4).Ticks,$true),@($now.AddMinutes(-1).Ticks,$false),@($now.AddMinutes(16).Ticks,$false),@('abc',$false),@([long]::MaxValue,$false),@('-5',$false))) {
 Assert-Same "Mola sonu $($case[0])" ($null -ne $breakEnd.Invoke($null,[object[]]@([string]$case[0],$now))) $case[1]
}
Write-Output 'PASS: Mola suresi hizmet yeniden baslarken dogru okunuyor.'

$folder=Join-Path ([IO.Path]::GetTempPath()) ('gdpi-test-'+[Guid]::NewGuid().ToString('N')); [void][IO.Directory]::CreateDirectory($folder)
$installDir=$program.GetProperty('InstallDir',$static); $previous=$installDir.GetValue($null); $previousProxy=[Net.WebRequest]::DefaultWebProxy
try {
 $installDir.SetValue($null,$folder)
 # No engine output yet: the console says so instead of staying on "reading".
 $console=(Get-AppType 'EngineConsoleForm').GetConstructors($instance)[0].Invoke([object[]]@($false))
 try {
  $label=$console.GetType().GetField('state',$instance).GetValue($console); $waiting=$label.Text
  $console.GetType().GetMethod('ReadFrame',$instance).Invoke($console,$null) | Out-Null
  $limit=[DateTime]::UtcNow.AddSeconds(5); while($label.Text -ceq $waiting -and [DateTime]::UtcNow -lt $limit) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20 }
  if($label.Text -ceq $waiting) { throw 'Konsol, cikti yokken okunuyor yazisinda kaldi' }
 } finally { $console.Dispose() }
 Write-Output 'PASS: Konsol cikti yokken bunu soyluyor.'

 # The service writes while the app reads, and neither gets in the other's way.
 $engineConsole=Get-AppType 'EngineConsole'; $path=Join-Path $folder 'engine-console.log'
 $engineConsole.GetMethod('Write',$static).Invoke($null,[object[]]@($engineConsole.GetMethod('Encode',$static).Invoke($null,[object[]]@(0,'running',7,'x')))) | Out-Null
 $writer=[IO.FileStream]::new($path,'Open','Write','Read'); try { Assert-Same 'Yazilirken okuma' $engineConsole.GetMethod('IsRunning',$static).Invoke($null,[object[]]@(0)) $true } finally { $writer.Dispose() }
 Write-Output 'PASS: Konsol dosyasi yazilirken okunabiliyor.'

 # A proxy that refuses is not a site that opens. Everything stays on this computer.
 Add-Type -TypeDefinition 'using System.Net; using System.Net.Sockets; using System.Text; using System.Threading; public static class RefusingProxy { public static int Start(string status) { var l=new TcpListener(IPAddress.Loopback,0); l.Start(); new Thread(delegate() { using(var c=l.AcceptTcpClient()) { var s=c.GetStream(); s.Read(new byte[4096],0,4096); var a=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+"\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"); s.Write(a,0,a.Length); s.Flush(); Thread.Sleep(200); } l.Stop(); }) { IsBackground=true }.Start(); return ((IPEndPoint)l.LocalEndpoint).Port; } }'
 foreach($answer in '407 Proxy Authentication Required','403 Forbidden') {
  [Net.WebRequest]::DefaultWebProxy=[Net.WebProxy]::new("http://127.0.0.1:$([RefusingProxy]::Start($answer))")
  $result=(Get-AppType 'AccessProbe').GetMethod('Run',$static).Invoke($null,[object[]]@('site.invalid'))
  Assert-Same "Proxy $answer" $result.GetType().GetField('Reached',$instance).GetValue($result) $false
  if($result.GetType().GetField('Detail',$instance).GetValue($result) -notlike "*($($answer.Substring(0,3)))") { throw 'Proxy yaniti ayrintida yok' }
 }
 Write-Output 'PASS: Proxy reddi site acildi sayilmiyor.'
} finally { [Net.WebRequest]::DefaultWebProxy=$previousProxy; $installDir.SetValue($null,$previous); [IO.Directory]::Delete($folder,$true) }

# A shared service host above a process is not its owner.
$hosts=@{}; Get-CimInstance Win32_Process | ForEach-Object { $hosts[[int]$_.ProcessId]=$_ }
$services=(Get-AppType 'EngineOwner').GetMethod('RunningServices',$static).Invoke($null,$null)
$child=$hosts.Values | Where-Object { $parent=$hosts[[int]$_.ParentProcessId]; $parent -and $parent.Name -eq 'svchost.exe' -and $services.ContainsKey([int]$parent.ProcessId) -and -not $services.ContainsKey([int]$_.ProcessId) } | Select-Object -First 1
if($child) { Assert-Same "Sahip $($child.Name)" ($null -eq (Get-AppType 'EngineOwner').GetMethod('Find',$static).Invoke($null,[object[]]@([int]$child.ProcessId))) $true; Write-Output 'PASS: svchost altindaki motor alakasiz hizmete yazilmiyor.' }

# A start command that arrives while the service is first read waits for it, and the pill notices a break that stopped.
$main=[Activator]::CreateInstance((Get-AppType 'MainForm'),$instance,$null,[object[]]@($false,[Nullable[bool]]$false),$null)
try {
 $field={ param($name) $main.GetType().GetField($name,$instance) }
 (& $field 'available').SetValue($main,$false); (& $field 'stateReadPending').SetValue($main,$true)
 $main.GetType().GetMethod('DispatchCommand',$instance).Invoke($main,[object[]]@('start')) | Out-Null
 Assert-Same 'Bekleyen komut' (& $field 'pendingCommand').GetValue($main) 'start'
 $key=$main.GetType().GetMethod('CaptureAccessContext',$instance); $before=$key.Invoke($main,$null); (& $field 'busy').SetValue($main,$true); $after=$key.Invoke($main,$null); (& $field 'busy').SetValue($main,$false)
 $keyField=$before.GetType().GetField('Key',$instance); Assert-Same 'Test sonuclari' $keyField.GetValue($after) $keyField.GetValue($before)
 $menu=(& $field 'languageMenu').GetValue($main)
} finally { $main.Dispose() }
Assert-Same 'Dil menusu' $menu.IsDisposed $true
Write-Output 'PASS: Ilk komut kaybolmuyor, baslangic ayari sonuclari silmiyor, dil menusu birakiliyor.'

# Every text shown in these places has a translation.
$text=(Get-AppType 'L').GetMethod('T',$static); $current=(Get-AppType 'L').GetProperty('Current',$static); $table=[IO.File]::ReadAllText((Join-Path $root 'src\LangTable.cs'))
foreach($start in 'Proxy hatas','Proxy ba','Test edilemedi','Kontrol ediliyor','Kontrol edilemedi','Tekrar denersen','Geri y') {
 $found=[regex]::Match($table,'\{"('+$start+'[^"]*)",new'); if(-not $found.Success) { throw "Ceviri yok: $start" }
 foreach($language in 'en','ru') { $current.SetValue($null,$language); if($text.Invoke($null,[object[]]@($found.Groups[1].Value)) -ceq $found.Groups[1].Value) { throw "$language cevirisi yok: $start" } }
}
$current.SetValue($null,'tr')
Write-Output 'PASS: Yeni metinler cevrili.'
