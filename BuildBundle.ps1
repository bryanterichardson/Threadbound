# Assemble a Windows-only resource from the existing, hash-pinned archives.
# No network fallback. Extract only manifest entries for mod dependencies.
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
Add-Type -AssemblyName System.IO.Compression.FileSystem
$inputs=[ordered]@{
    'work\pack.zip'='597EDDE201ED61438EFCCCC2A00A6829CC4B3BA816F9BDFEAF26054EFD893F6D'
    'work\enemy.zip'='4B97F5936D36AC0F69866F59AFCBEC1AC1F9E0CEFF3E4239ED694540F5DFEB2B'
    'work\SSMP.zip'='286FA74793999277E2EE64176D1287C7CABD045F4262BFEE77514952B3970D7A'
    'work\src.zip'='001D76715E5617AE1AA9014F6430DB1DEF59B50D6700389D14EBAB59FD4187D6'
    'work\redistribution\Doorstop-source.zip'='209CDB4C98A67668DCD868FC35388042ADF253AB732DDC35A0785B753B53421E'
}
foreach($x in $inputs.GetEnumerator()){
    if((Get-FileHash -LiteralPath $x.Key).Hash -ne $x.Value){throw "Unverified input $($x.Key)"}
}
function New-BundleArchive($name){
    $p=Join-Path $PWD $name
    if((Test-Path $p) -and ((Get-Item -LiteralPath $p).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unexpected link'}
    $stream=[IO.File]::Open($p,[IO.FileMode]::Create,[IO.FileAccess]::Write)
    return [IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create)
}
function Add-BundleFile($bundle,$name,$path){
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($bundle,(Resolve-Path -LiteralPath $path).Path,$name)
}
function Copy-BundleEntry($bundle,$name,$source,$key,$hash){
    $zip=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $source).Path)
    try{
        $entry=$zip.GetEntry($key)
        if(!$entry){throw "Missing $key in $source"}
        $buf=[IO.MemoryStream]::new()
        $read=$entry.Open()
        try{$read.CopyTo($buf)}finally{$read.Dispose()}
        $buf.Position=0
        if($hash -and (Get-FileHash -InputStream $buf).Hash -ne $hash){throw "Manifest mismatch for $name"}
        $buf.Position=0
        $write=$bundle.CreateEntry($name).Open()
        try{$buf.CopyTo($write)}finally{$write.Dispose();$buf.Dispose()}
    }finally{$zip.Dispose()}
}
$runtime=New-BundleArchive 'work\Runtime.zip'
try{
    $records=Get-Content dist/verified.json -Raw|ConvertFrom-Json
    $count=0
    foreach($row in $records){
        $name=$row.File.Replace('\','/')
        if($name -in 'winhttp.dll','steam_appid.txt' -or $name -match '^BepInEx/core/[^/]+\.dll$'){
            Copy-BundleEntry $runtime $name 'work/pack.zip' "BepInExPack/$name" $row.Hash
        }elseif($name -in 'BepInEx/plugins/SSMP/SSMP.dll','BepInEx/plugins/SSMP/BouncyCastle.Cryptography.dll'){
            Copy-BundleEntry $runtime $name 'work/SSMP.zip' ([IO.Path]::GetFileName($name)) $row.Hash
        }elseif($name -eq 'BepInEx/plugins/EnemySyncRevamped/EnemySyncRevamped.dll'){
            Copy-BundleEntry $runtime $name 'work/enemy.zip' 'EnemySyncRevamped.dll' $row.Hash
        }else{continue}
        $count++
    }
    if($count -ne 17){throw "Expected 17 dependency files. Got $count"}
    Copy-BundleEntry $runtime 'BepInEx/config/BepInEx.cfg' 'work/pack.zip' 'BepInExPack/BepInEx/config/BepInEx.cfg' $null
}finally{$runtime.Dispose()}
$notices=New-BundleArchive 'work\ThirdParty.zip'
try{
    foreach($name in 'BepInEx','Cecil','Harmony','HarmonyX','Interop','MonoMod','BouncyCastle'){
        Add-BundleFile $notices "Licenses/$name.txt" "docs/licenses/$name.txt"
    }
    Add-BundleFile $notices 'Licenses/Threadbound.txt' 'LICENSE'
    Add-BundleFile $notices 'Licenses/EnemySyncRevamped.txt' 'docs/licenses/EnemySyncRevamped.txt'
    Copy-BundleEntry $notices 'Licenses/SSMP.txt' 'work/src.zip' 'SSMP-0.3.2/LICENSE' $null
    Copy-BundleEntry $notices 'Licenses/UnityDoorstop.txt' 'work/redistribution/Doorstop-source.zip' 'UnityDoorstop-4.4.1/LICENSE' $null
    Add-BundleFile $notices 'Source/SSMP-0.3.2.zip' 'work/src.zip'
    Add-BundleFile $notices 'Source/UnityDoorstop-4.4.1.zip' 'work/redistribution/Doorstop-source.zip'
}finally{$notices.Dispose()}
