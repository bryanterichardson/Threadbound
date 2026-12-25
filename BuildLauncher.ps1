param([string]$Game='C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight Silksong')
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
./manifest.ps1 -Game $Game
./BuildBundle.ps1
$resources=foreach($item in 'verified.json','Threadbound.Guard.dll','Threadbound.Saves.dll','Threadbound.dll'){"/resource:dist\$item,$item"}
$resources+=@('/resource:work\Runtime.zip,Runtime.zip','/resource:work\ThirdParty.zip,ThirdParty.zip')
$refs='System.Windows.Forms','System.Web.Extensions','System.IO.Compression'|ForEach-Object {"/reference:$_.dll"}
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /optimize+ @refs @resources /out:dist\Threadbound.Launch.exe src\Launch.cs src\SteamOverlay.cs src\SteamLibrary.cs src\Bootstrap.cs src\GameLinks.cs src\Recovery.cs
if($LASTEXITCODE){throw 'Launcher build failed'}
