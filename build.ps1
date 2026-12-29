<#
Build with Windows PowerShell 5.1 from the repository root.
Check the archive hashes in BuildBundle.ps1 before extracting.

Expand-Archive work/pack.zip work/pack      # BepInExPack Silksong 5.4.2304
Expand-Archive work/SSMP.zip work/SSMP      # SSMP 0.3.2 release binaries
Expand-Archive work/enemy.zip work/enemy    # Enemy Sync Revamped 1.0.4

For the launcher, copy these files from Source in the installed profile's ThirdParty.zip.
  SSMP-0.3.2.zip           -> work/src.zip
  UnityDoorstop-4.4.1.zip -> work/redistribution/Doorstop-source.zip

Run ./build.ps1 then ./BuildLauncher.ps1. Both accept -Game for another Steam library.
#>
param([string]$Game='C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight Silksong')
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$m=Join-Path $Game 'Hollow Knight Silksong_Data\Managed'
if((Get-FileHash "$m\Assembly-CSharp.dll").Hash -ne '38B721584AC2B205BF0771A55DEF07F93C1E6270E1CC2927EAB078DE803A2139'){throw 'Wrong game build'}
$refs=@('mscorlib','netstandard','System','System.Core','UnityEngine','UnityEngine.CoreModule','UnityEngine.IMGUIModule','UnityEngine.InputLegacyModule','UnityEngine.TextRenderingModule','Assembly-CSharp','PlayMaker','TeamCherry.SharedUtils','TeamCherry.Localization','UnityEngine.Physics2DModule','UnityEngine.ParticleSystemModule','TeamCherry.TK2D','UnityEngine.UI','UnityEngine.UIModule','com.rlabrecque.steamworks.net') | ForEach-Object {"/reference:$m\$_.dll"}
[void][IO.Directory]::CreateDirectory((Join-Path $PWD 'dist'))
$core='work\pack\BepInExPack\BepInEx\core'
foreach($target in @('Saves','Guard','Threadbound')){
  $file="src\$target.cs"
  $out="Threadbound.$target.dll"
  if($target -eq 'Threadbound'){$file='src\party\*.cs';$out='Threadbound.dll'}
  & $csc /nologo /noconfig /nostdlib+ /target:library /optimize+ "/out:dist\$out" @refs "/reference:$core\BepInEx.dll" "/reference:$core\Mono.Cecil.dll" "/reference:$core\0Harmony.dll" /reference:work\SSMP\SSMP.dll /reference:work\enemy\EnemySyncRevamped.dll $file
  if($LASTEXITCODE){throw "$target build failed"}
}
