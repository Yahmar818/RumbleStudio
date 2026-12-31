# Baut RumbleStudio.exe mit dem C#-Compiler, der bei Windows dabei ist. Es muss nichts installiert werden.
#   .\build.ps1                 die App
#   .\build.ps1 -Test CoreTest  ein Testprogramm aus dem Ordner test
param([string]$Test, [string]$Out)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot; $fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'System.dll','System.Core.dll','System.Xml.dll','System.Xml.Linq.dll','System.Xaml.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll','System.Windows.Forms.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\UIAutomationTypes.dll','WPF\UIAutomationProvider.dll'
$a = @('/nologo','/optimize+','/platform:x64','/codepage:65001','/utf8output','/warn:3','/nowarn:4014,1998') + ($refs | ForEach-Object { "/r:$fw\$_" })
# Windows ML steckt in Windows und laesst den Bildfilter laufen
$a += "/r:$fw\System.Runtime.dll","/r:$fw\System.Runtime.InteropServices.WindowsRuntime.dll"; foreach ($x in 'Foundation','AI','Storage') { $a += "/r:$env:WINDIR\System32\WinMetadata\Windows.$x.winmd" }
$a += "/resource:$root\res\filter.onnx,filter","/resource:$root\res\anime.onnx,anime","/resource:$root\res\cutout.onnx,cutout","/resource:$root\res\lizenzen.txt,lizenzen","/resource:$root\res\english.txt,english"
foreach ($x in 'profiles','posters','trim','plates','icons','film') { $a += "/resource:$root\res\$x.gz,$x" }
if (Test-Path "$root\res\originals.bin") { $a += "/resource:$root\res\originals.bin,originals" }
foreach ($x in 'Theme.xaml','Window.xaml') { $a += "/resource:$root\res\$x,$x" }
if ($Test) {
  if (-not $Out) { $Out = "$root\test\$Test.exe" }
  $a += "/target:exe","/out:$Out","/main:RumbleStudio.$Test"; $extra = "$root\test\$Test.cs"
} else {
  if (-not $Out) { $Out = "$root\RumbleStudio.exe" }
  $a += "/target:winexe","/out:$Out","/main:RumbleStudio.App","/win32icon:$root\res\rumblestudio.ico","/win32manifest:$root\res\app.manifest"
}
$a += (Get-ChildItem "$root\src\*.cs").FullName; if ($Test) { $a += $extra }
& "$fw\csc.exe" $a
if ($LASTEXITCODE) { throw "Compiler meldet Fehler $LASTEXITCODE" }
"gebaut: $Out  ($([math]::Round((Get-Item $Out).Length/1KB)) KB)"
