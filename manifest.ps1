param([string]$Game='C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight Silksong')
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
if((Get-FileHash "$Game\Hollow Knight Silksong_Data\Managed\Assembly-CSharp.dll").Hash -ne '38B721584AC2B205BF0771A55DEF07F93C1E6270E1CC2927EAB078DE803A2139'){throw 'Wrong Steam build'}
$files=[ordered]@{}
foreach($name in 'Hollow Knight Silksong.exe','Hollow Knight Silksong_Data\Managed\Assembly-CSharp.dll','UnityPlayer.dll','UnityCrashHandler64.exe'){
    $files[$name]=Join-Path $Game $name
}
$pack='work\pack\BepInExPack'
foreach($name in 'winhttp.dll','steam_appid.txt'){$files[$name]=Join-Path $pack $name}
foreach($dll in Get-ChildItem "$pack\BepInEx\core" -File -Filter *.dll){$files["BepInEx\core\$($dll.Name)"]=$dll.FullName}
$files['BepInEx\patchers\Threadbound.Saves.dll']='dist\Threadbound.Saves.dll'
$files['BepInEx\plugins\Threadbound.Guard.dll']='dist\Threadbound.Guard.dll'
$files['BepInEx\plugins\SSMP\Threadbound.dll']='dist\Threadbound.dll'
$files['BepInEx\plugins\EnemySyncRevamped\EnemySyncRevamped.dll']='work\enemy\EnemySyncRevamped.dll'
foreach($name in 'SSMP.dll','BouncyCastle.Cryptography.dll'){$files["BepInEx\plugins\SSMP\$name"]="work\SSMP\$name"}
$files.GetEnumerator()|ForEach-Object {[pscustomobject]@{File=$_.Key;Hash=(Get-FileHash -LiteralPath $_.Value).Hash}}|ConvertTo-Json|Set-Content dist/verified.json -Encoding utf8
