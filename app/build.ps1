param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot),
    [string]$OutputDir = $Root,
    [switch]$Test,
    [switch]$Package,
    [switch]$Runner
)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if(!(Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$Root=(Resolve-Path -LiteralPath $Root).Path
$OutputDir=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDir)
if($Package -or $Runner){$Test=$true}
$project=Split-Path -Parent $PSScriptRoot
$assets=Join-Path $Root 'assets_v2'
$manifestPath=Join-Path $assets 'skin_manifest.json'
$manifest=Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
$frames=@($manifest.characters.feilong.poses)+@($manifest.characters.feiyu.poses)+@($manifest.characters.maomao.poses)+@($manifest.props)
foreach($id in @('feilong','feiyu','maomao')) {
    if(@($manifest.characters.$id.poses).Count -ne 24){ throw "Expected 24 poses for $id" }
}
if(@($manifest.props).Count -ne 6){throw 'Expected 6 props'}
$build=@('/nologo','/langversion:5','/optimize+','/codepage:65001','/target:winexe','/win32manifest:app.manifest','/platform:anycpu',
         '/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll',
         "/res:$manifestPath,skin_manifest.json",'/res:banter.txt,banter','/res:cheers.txt,cheers')
foreach($item in $frames) {
    if($item.file -notmatch '^(sprites/(feilong|feiyu|maomao)/|props/)[a-zA-Z0-9_]+\.png$') {throw "Unexpected asset path $($item.file)"}
    $full=Join-Path $assets $item.file
    if(!(Test-Path -LiteralPath $full -PathType Leaf)) {throw "Missing asset $($item.file)"}
    $build+="/res:$full,$($item.file)"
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
$temp=Join-Path $env:TEMP ([guid]::NewGuid().ToString('N')+'.ico')
Push-Location -LiteralPath $PSScriptRoot
try {
    # Single-entry ICO wrapper around the existing 256 px star.
    $star=[IO.File]::ReadAllBytes((Join-Path $assets 'props\prop_star_gold.png'))
    $icon=[byte[]]@(0,0,1,0,1,0,0,0,0,0,1,0,32,0)
    $icon+=[BitConverter]::GetBytes([int]$star.Length)
    $icon+=[BitConverter]::GetBytes([int]22)
    [IO.File]::WriteAllBytes($temp,($icon+$star))
    $units=@('Program.cs')
    foreach($module in @('core','ui','quota','activity','checks')){
        $units+=@(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot $module) -Filter '*.cs' -File | Sort-Object Name |
             ForEach-Object { Join-Path $module $_.Name })
    }
    & $compiler @build "/win32icon:$temp" "/out:$exe" @units
    if($LASTEXITCODE -ne 0){throw 'Compilation failed.'}
    Write-Output ("Compiled {0} assets -> {1}" -f $frames.Count,$exe)
} finally {
    Pop-Location
    if([IO.File]::Exists($temp)){[IO.File]::Delete($temp)}
}
if(!$Test){return}
# A fresh directory and isolated profile prevent an earlier success report from passing this build.
$testArgs=if($Runner){'--test --runner'}else{'--test'}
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
@("三小只同居屋  v$version  试住版","已通过 $passed 项$suite。24 小时常驻验收需独立进行。","程序 SHA-256  $hash") | Set-Content -LiteralPath $info -Encoding UTF8
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$packageFiles=@($exe,$usage,$info,(Join-Path $project 'LICENSE'),(Join-Path $project 'ASSETS-LICENSE.md'))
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
