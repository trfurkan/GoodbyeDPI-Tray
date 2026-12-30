$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$root = Split-Path $PSScriptRoot -Parent
$sourceDir = Join-Path $root 'src'
$icon = Join-Path $root 'assets\app.ico'
if (-not (Test-Path -LiteralPath $icon)) { & (Join-Path $PSScriptRoot 'make-icon.ps1') }
$branding = @("/win32icon:$icon", "/resource:$icon,GoodbyeTray.AppIcon")
$version = [regex]::Match([IO.File]::ReadAllText((Join-Path $sourceDir 'AppInfo.cs')), 'Version="([0-9.]+)"').Groups[1].Value
$notes = Join-Path $root "docs/RELEASE-v$version.md"
if (-not (Test-Path -LiteralPath $notes)) { throw "Missing release notes: $notes" }
$branding += "/resource:$notes,GoodbyeTray.ReleaseNotes"
$vendorDir = Join-Path $root 'vendor\goodbyedpi'
$appDir = Join-Path $root 'build\app'
$features = @()
New-Item -ItemType Directory -Path $appDir -Force | Out-Null
$shared = @("$sourceDir\AppInfo.cs", "$sourceDir\WindowsIntegration.cs", "$sourceDir\AppCommands.cs", "$sourceDir\EngineService.cs", "$sourceDir\EngineConsoleForm.cs", "$sourceDir\AccessTestForm.cs", "$sourceDir\UpdateCheck.cs", "$sourceDir\LicenseForm.cs", "$sourceDir\Lang.cs", "$sourceDir\LangTable.cs", "$sourceDir\LangTr.cs", "$sourceDir\ProfileSearch.cs", "$sourceDir\ConnectionTools.cs", "$sourceDir\ProfileSearchForm.cs", "$sourceDir\ReleaseNotesForm.cs", "$sourceDir\UpdateDownloadForm.cs", "$sourceDir\Toast.cs", "$sourceDir\Motion.cs","$sourceDir\ReportForm.cs", "$sourceDir\SiteListForm.cs", "$sourceDir\AccessPanel.cs", "$sourceDir\UpdateSignature.cs", "$sourceDir\DialogKit.cs", "$sourceDir\OtherTools.cs")
$wpf = Join-Path (Split-Path $compiler -Parent) 'WPF'
$references = @("/reference:System.Web.Extensions.dll", "/reference:$wpf\PresentationFramework.dll", "/reference:$wpf\PresentationCore.dll", "/reference:$wpf\WindowsBase.dll")
# Windows notifications come from the Windows Runtime metadata that ships with Windows 10/11.
$winmd = Join-Path $env:WINDIR 'System32\WinMetadata'
$references += @("/reference:$winmd\Windows.UI.winmd", "/reference:$winmd\Windows.Data.winmd", "/reference:$winmd\Windows.Foundation.winmd", "/reference:$(Split-Path $compiler -Parent)\System.Runtime.dll", "/reference:$(Split-Path $compiler -Parent)\System.Runtime.InteropServices.WindowsRuntime.dll","/reference:System.Runtime.WindowsRuntime.dll", "/nowarn:1701")
$output = Join-Path $appDir 'GoodbyeDPI.Tray.exe'
& $compiler /nologo /target:winexe /platform:anycpu /optimize+ @branding @references @features "/out:$output" "/win32manifest:$sourceDir\app.manifest" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.ServiceProcess.dll /main:GoodbyeTray.Program "$sourceDir\Program.cs" "$sourceDir\MainForm.cs" "$sourceDir\Setup.cs" @shared
if ($LASTEXITCODE -ne 0) { throw 'Derleme başarısız.' }
Copy-Item -LiteralPath (Join-Path $sourceDir 'App.config') -Destination ($output + '.config') -Force
Write-Output "Derlendi: $output"
$root = Split-Path $PSScriptRoot -Parent
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$setup = Join-Path $dist 'GoodbyeDPI-Installer.exe'
$resources = @("/resource:$output,payload/GoodbyeDPI.Tray.exe", "/resource:$output.config,payload/GoodbyeDPI.Tray.exe.config")
$resources += "/resource:$root\LICENSE,payload/licenses/LICENSE-goodbyedpi-tray.txt"
$resources += "/resource:$root\NOTICE,payload/licenses/NOTICE-goodbyedpi-tray.txt"
$resources += "/resource:$root\THIRD_PARTY_NOTICES.md,payload/licenses/THIRD_PARTY_NOTICES.md"
foreach ($folder in @('x86','x86_64','licenses')) {
 foreach ($file in Get-ChildItem -LiteralPath (Join-Path $vendorDir $folder) -File) {
  $resources += '/resource:{0},payload/{1}/{2}' -f $file.FullName,$folder,$file.Name
 }
}
# Two installers: the main one carries both engines and works on every Windows; the 32-bit one carries only the 32-bit files.
# The 32-bit name must not start with "GoodbyeDPI-Installer": installed apps and the site take the first release file with that name as the update.
$setup32 = Join-Path $dist 'GoodbyeDPI-32bit-Installer.exe'
$resources32 = @($resources | Where-Object { $_ -notmatch ',payload/(x86_64/|x86/WinDivert64\.sys$)' })
$hashes = @()
foreach ($package in @(@{ Out = $setup; Files = $resources }, @{ Out = $setup32; Files = $resources32 })) {
 $payload = $package.Files
 & $compiler /nologo /target:winexe /platform:anycpu /optimize+ @branding @references @features /main:GoodbyeTray.Setup "/out:$($package.Out)" "/win32manifest:$sourceDir\app.manifest" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.ServiceProcess.dll @payload "$sourceDir\Program.cs" "$sourceDir\MainForm.cs" "$sourceDir\Setup.cs" @shared
 if ($LASTEXITCODE -ne 0) { throw 'Kurulum paketi derlenemedi.' }
 $hashes += '{0}  {1}' -f (Get-FileHash -LiteralPath $package.Out -Algorithm SHA256).Hash, (Split-Path $package.Out -Leaf)
 Write-Output "Kurucu: $($package.Out)"
}
$hashes | Set-Content -LiteralPath (Join-Path $dist 'SHA256.txt')
