param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot),
    [string]$OutputDir = $Root,
    [switch]$Test,
    [switch]$Package,
    [switch]$WatchTest,
    [switch]$ParlorBench,
    [switch]$HandleTest,
    [switch]$Runner,
    [switch]$PruneTests,
    [switch]$PreviewPrune
)
$ErrorActionPreference = 'Stop'
# Keep this opt-in. The run directory may also contain manually saved reports.
function Remove-OldTrioTestRuns([bool]$Preview,[string]$CurrentRun='') {
    $checks=Join-Path $PSScriptRoot 'checks'
    $folder=Join-Path $checks 'artifacts'
    if(!(Test-Path -LiteralPath $folder -PathType Container)){return}
    foreach($path in $PSScriptRoot,$checks,$folder){
        if((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Refusing linked folder $path"}
    }
    $root=(Resolve-Path -LiteralPath $folder).Path
    $runs=@(Get-ChildItem -LiteralPath $root -Directory | Where-Object {
        $_.Name -cmatch '^\d{8}-\d{6}-[a-f0-9]{6}$' -and
        !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -and
        (Test-Path -LiteralPath (Join-Path $_.FullName 'test-result.txt') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $_.FullName '三小只同居屋-试住版.exe') -PathType Leaf)
    } | Sort-Object Name -Descending)
    $allowed=@('三小只同居屋-试住版.exe','test-result.txt','版本信息.txt','package.zip',
        'activity.png','care-journal.png','care-studio.png','companions.png','gallery.png','habits.png','hover.png',
        'journal.png','moods.png','neighbors.png','play.png','theatre.png','today.png','work.png','bindings.png',
        'offline.png','star-pass.png','emotion-care.png','emotion-echo.png','emotion-peek.png','emotion.png',
        'door.png','door-batch.png','parlor.png','parlor-steps.png','parlor-empty.png','home-board.png','home-detail.png','home-compact.png','home-night.png','home-seated.png','home-seats.png','home-rest.png','watch-gaze.png','watch-poses.png','home-stars.png','home-meal.png','gallery-props.png','gallery-watch.png','star-swap.png','watch-life.png','watch-picker.png')
    foreach($old in ($runs | Select-Object -Skip 5)){
        if($old.Name -eq $CurrentRun){continue}
        $path=(Resolve-Path -LiteralPath $old.FullName).Path
        if([IO.Path]::GetDirectoryName($path) -ne $root -or
           ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unsafe run path'}
        $files=@(Get-ChildItem -LiteralPath $path -Force)
        if($files | Where-Object {$_.PSIsContainer -or $_.Attributes -band [IO.FileAttributes]::ReparsePoint -or $_.Name -notin $allowed}){
            Write-Output "Keep custom files in $path"
            continue
        }
        if($Preview){Write-Output "Would prune $path";continue}
        foreach($file in $files){Remove-Item -LiteralPath $file.FullName -ErrorAction Stop}
        [IO.Directory]::Delete($path,$false)
        Write-Output "Pruned $path"
    }
}
if($PreviewPrune){Remove-OldTrioTestRuns $true;return}
if($PruneTests -and !($Test -or $WatchTest -or $ParlorBench -or $HandleTest -or $Package -or $Runner)){Remove-OldTrioTestRuns $false;return}

$compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if(!(Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$Root=(Resolve-Path -LiteralPath $Root).Path
$OutputDir=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDir)
if($WatchTest -and $Runner){throw 'Live window checks require an interactive desktop'}
if($ParlorBench -and $Runner){throw "Room timings need a desktop"}
if($Package -or $Runner -or $WatchTest -or $ParlorBench -or $HandleTest){$Test=$true}
$project=Split-Path -Parent $PSScriptRoot
$assets=Join-Path $Root 'assets_v2'
$manifestPath=Join-Path $assets 'skin_manifest.json'
$manifest=Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
$frames=@($manifest.characters.feilong.poses)+@($manifest.characters.feiyu.poses)+@($manifest.characters.maomao.poses)+@($manifest.props)
foreach($id in @('feilong','feiyu','maomao')) {
    $poses=@($manifest.characters.$id.poses)
    if($poses.Count -ne 48 -or $manifest.characters.$id.sprite_count -ne 48){ throw "Expected 48 poses for $id" }
    for($i=0; $i -lt $poses.Count; $i++){
        $frame=$poses[$i]
        $prefix=('{0:00}_' -f ($i+1))
        if(!$frame.id.StartsWith($prefix) -or $frame.file -cne "sprites/$id/$($frame.id).png"){throw "Unexpected pose $id $prefix"}
        if($i -ge 42 -and $i -lt 44 -and (!$frame.palm_x -or !$frame.palm_y)){throw "Missing palm for $id $prefix"}
    }
}
if(@($manifest.props).Count -ne 12){throw 'Expected 12 props'}
if(@($frames.file | Sort-Object -Unique).Count -ne 156){throw 'Duplicate or missing asset paths'}
$build=@('/nologo','/langversion:5','/optimize+','/codepage:65001','/target:winexe','/win32manifest:app.manifest','/platform:anycpu',
         '/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll',
         "/res:$manifestPath,skin_manifest.json",'/res:banter.txt,banter','/res:cheers.txt,cheers')
$build+=@('/r:System.Runtime.dll','/r:System.Runtime.InteropServices.WindowsRuntime.dll','/r:System.Runtime.WindowsRuntime.dll',
          "/r:$env:windir\System32\WinMetadata\Windows.Foundation.winmd","/r:$env:windir\System32\WinMetadata\Windows.Graphics.winmd")
foreach($item in $frames) {
    if($item.file -notmatch '^(sprites/(feilong|feiyu|maomao)/|props/)[a-zA-Z0-9_]+\.png$') {throw "Unexpected asset path $($item.file)"}
    $full=Join-Path $assets $item.file
    if(!(Test-Path -LiteralPath $full -PathType Leaf)) {throw "Missing asset $($item.file)"}
    $build+="/res:$full,$($item.file)"
}
# The house is independent of the 156-frame character skin.
$door=Join-Path $assets 'house\house.png'
if(!(Test-Path -LiteralPath $door -PathType Leaf)){throw 'Missing house/house.png'}
$build+="/res:$door,house/house.png"
foreach($layer in 'room.png','furniture.png','parlor.json'){
    $resource=Join-Path $assets "house\$layer"
    if(!(Test-Path -LiteralPath $resource -PathType Leaf)){throw "Missing house/$layer"}
    $build+="/res:$resource,house/$layer"
}
$appName='三小只同居屋-试住版.exe'
$runId=(Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+[guid]::NewGuid().ToString('N').Substring(0,6)
if($Test){
    $run=Join-Path $PSScriptRoot ('checks\artifacts\'+$runId)
    [void][IO.Directory]::CreateDirectory($run)
    $exe=Join-Path $run $appName
}else{
    [void][IO.Directory]::CreateDirectory($OutputDir)
    $exe=Join-Path $OutputDir $appName
}
$houseIcon=Join-Path $assets 'house\house.ico'
if(!(Test-Path -LiteralPath $houseIcon -PathType Leaf)){throw 'Missing Windows icon'}
Push-Location -LiteralPath $PSScriptRoot
try {
    $units=@('Program.cs')
    foreach($module in @('core','ui','quota','activity','checks')){
        $units+=@(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot $module) -Filter '*.cs' -File | Sort-Object Name |
             ForEach-Object { Join-Path $module $_.Name })
    }
    & $compiler @build "/win32icon:$houseIcon" "/out:$exe" @units
    if($LASTEXITCODE -ne 0){throw 'Compilation failed.'}
    Write-Output ("Compiled {0} skin assets + desktop house -> {1}" -f $frames.Count,$exe)
} finally {
    Pop-Location
}
if(!$Test){return}
# A fresh directory and isolated profile prevent an earlier success report from passing this build.
$testArgs=if($Runner){'--test --runner'}else{'--test'}
if($ParlorBench){$testArgs+=' --parlor-bench'}
if($HandleTest){$testArgs+=' --handle-test'}
if($WatchTest){$testArgs+=' --watch-test'}
$proc=Start-Process -FilePath $exe -ArgumentList $testArgs -WorkingDirectory $run -PassThru -Wait -WindowStyle Hidden
$report=Join-Path $run 'test-result.txt'
if($proc.ExitCode -ne 0 -or !(Test-Path -LiteralPath $report)){
    if(Test-Path -LiteralPath $report){Get-Content -LiteralPath $report -Encoding UTF8 -First 4}
    throw "Self-test failed. No package produced. $run"
}
$lines=@(Get-Content -LiteralPath $report -Encoding UTF8)
$passed=@($lines | Where-Object {$_ -match '^PASS  '}).Count
if(!$passed -or ($lines -notmatch '^(PASS  |INFO  )') -or $lines[-1] -notmatch '^PASS  isolated profile'){
    throw "Incomplete self-test. No package produced. $report"
}
$version=(Get-Item -LiteralPath $exe).VersionInfo.FileVersion
if($version -notmatch '^\d+\.\d+\.\d+\.\d+$'){throw 'Cannot read application version'}
$version=([version]$version).ToString(3)
"PASS $passed isolated checks. $run"
if($PruneTests){Remove-OldTrioTestRuns $false $runId}
if(!$Package){return}
$usage=Join-Path $project '使用说明.txt'
if(!(Test-Path -LiteralPath $usage -PathType Leaf)){throw 'Missing usage notes'}
$release=Join-Path $OutputDir '发布'
[void][IO.Directory]::CreateDirectory($release)
$name="三小只同居屋-试住版-v$version.zip"
$zip=Join-Path $release $name
if(Test-Path -LiteralPath $zip){$zip=Join-Path $release ("三小只同居屋-试住版-v$version-$runId.zip")}
$pending=Join-Path $run 'package.zip'
$hash=(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
$info=Join-Path $run '版本信息.txt'
$suite=if($Runner){'Runner 隔离自测（不含物理桌面命中）'}else{'桌面隔离自测'}
if($ParlorBench){$suite+='（含客厅开合、静置与资源回收）'}
if($HandleTest){$suite+='（含面板及句柄循环）'}
if($WatchTest){$suite+='（含真实单窗口采集自测）'}
@("三小只同居屋  v$version  试住版","已通过 $passed 项$suite。24 小时常驻验收需独立进行。","程序 SHA-256  $hash") | Set-Content -LiteralPath $info -Encoding UTF8
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$packageFiles=@($exe,$usage,$info,(Join-Path $project '创建桌面快捷方式.ps1'),(Join-Path $project 'LICENSE'),(Join-Path $project 'ASSETS-LICENSE.md'))
foreach($file in $packageFiles){
    if(!(Test-Path -LiteralPath $file -PathType Leaf) -or (Get-Item -LiteralPath $file).Length -eq 0){
        throw ("Missing or empty package input: {0}" -f [IO.Path]::GetFileName($file))
    }
}
$pkg=[IO.Compression.ZipFile]::Open($pending,[IO.Compression.ZipArchiveMode]::Create,[Text.Encoding]::UTF8)
try{
    foreach($file in $packageFiles){
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($pkg,$file,[IO.Path]::GetFileName($file))
    }
}finally{$pkg.Dispose()}
$check=[IO.Compression.ZipFile]::OpenRead($pending)
try{
    if($check.Entries.Count -ne $packageFiles.Count){throw 'Unexpected release contents'}
    foreach($file in $packageFiles){
        $stream=$check.GetEntry([IO.Path]::GetFileName($file)).Open()
        try{
            if((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $file).Hash){throw 'Package verification failed'}
        }finally{$stream.Dispose()}
    }
}finally{$check.Dispose()}
[IO.File]::Copy($pending,$zip,$false)
if((Get-FileHash -LiteralPath $zip).Hash -ne (Get-FileHash -LiteralPath $pending).Hash){throw 'Package changed during copy'}
$digest=(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$zip.sha256",("$digest  "+[IO.Path]::GetFileName($zip)+"`n"),[Text.UTF8Encoding]::new($false))
"Verified package: $zip"
