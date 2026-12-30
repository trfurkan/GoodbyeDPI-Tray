$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$asm=[Reflection.Assembly]::LoadFile((Join-Path $root 'build/app/GoodbyeDPI.Tray.exe'))
$flags=[Reflection.BindingFlags]'NonPublic,Static'
$program=$asm.GetType('GoodbyeTray.Program')
foreach($name in @('Args','Names')) {
 $member=$program.GetField($name,$flags); $catalog=if($member){$member.GetValue($null)}else{$program.GetProperty($name,$flags).GetValue($null)}
 if($catalog.Length -ne 7) { throw "Unexpected $name catalog" }
}
$parse=$program.GetMethod('OwnedProfileFromPath',$flags)
$upgrade=$program.GetMethod('UpgradeProfile',$flags)
for($id=0;$id -lt 12;$id++) {
 $path=$program.GetMethod('Binary',$flags).Invoke($null,@($id))
 if($parse.Invoke($null,@($path)) -ne $id) { throw "Lost ownership of profile $id" }
 $expected=if($id -lt 7) { $id } else { 0 }
 if($upgrade.Invoke($null,@($id)) -ne $expected) { throw "Wrong migration for profile $id" }
}
foreach($path in @($null,'"C:\foreign\app.exe" --engine-service 9')) {
 if($parse.Invoke($null,[object[]]@($path)) -ne -1) { throw 'Foreign service accepted' }
}
$setup=[Reflection.Assembly]::LoadFile((Join-Path $root 'dist/GoodbyeDPI-Installer.exe'))
$files=$setup.GetType('GoodbyeTray.Setup').GetField('Files',$flags).GetValue($null)
foreach($file in $files) { if($setup.GetManifestResourceNames() -notcontains "payload/$file") { throw "Missing $file" } }
# The main installer carries both engines, the 32-bit one only what 32-bit Windows needs.
$setup32=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $root 'dist/GoodbyeDPI-32bit-Installer.exe')))
foreach($case in @(@($setup,$true),@($setup32,$false))) {
 $type=$case[0].GetType('GoodbyeTray.Setup')
 $want=@($type.GetMethod('FilesFor',$flags).Invoke($null,[object[]]@($case[1])) | ForEach-Object { "payload/$_" } | Sort-Object)
 $have=@($case[0].GetManifestResourceNames() | Where-Object { $_ -like 'payload/*' } | Sort-Object)
 if(($want -join '|') -ne ($have -join '|')) { throw "Wrong payload, 64 bit: $($case[1])" }
 if($type.GetProperty('Only32Bit',$flags).GetValue($null) -eq $case[1]) { throw 'Installer kind not recognized' }
}
if(@($setup32.GetManifestResourceNames() | Where-Object { $_ -match 'x86_64|WinDivert64' }).Count) { throw '64-bit files in the 32-bit installer' }
Add-Type -AssemblyName System.Windows.Forms
$form=[Activator]::CreateInstance($asm.GetType('GoodbyeTray.MainForm'),[object[]]@($false))
try {
 $instance=[Reflection.BindingFlags]'NonPublic,Instance'
 $form.GetType().GetField('timer',$instance).GetValue($form).Stop()
 $form.Show()
 if($form.GetType().GetField('profiles',$instance).GetValue($form).Items.Count -ne 7) { throw 'Missing standard profiles' }
} finally { $form.Dispose() }
Write-Output 'PASS: Standard payload, seven profiles, all twelve legacy service IDs and migration. No service changes.'
