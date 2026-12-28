#requires -Version 5.1
# The monitor never starts, controls or closes the measured application.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][ValidateRange(1,2147483647)][int]$ProcessId,
    [ValidateRange(1,2147483647)][int]$DurationSeconds=86400,
    [ValidateRange(1,60)][int]$IntervalSeconds=60,
    [string]$OutputDir=(Join-Path (Split-Path -Parent $PSScriptRoot) '测试输出\soak')
)
$ErrorActionPreference='Stop'
if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) { throw '此采样工具需要 Windows。' }

if (-not ('TrioSoak.SystemInfo' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
namespace TrioSoak {
    public static class SystemInfo {
        [DllImport("user32.dll", SetLastError=true)]
        public static extern uint GetGuiResources(IntPtr hProcess, uint kind);
        [DllImport("kernel32.dll")] public static extern uint GetActiveProcessorCount(ushort group);
        [DllImport("kernel32.dll")] public static extern ulong GetTickCount64();
        [DllImport("kernel32.dll")] static extern bool QueryUnbiasedInterruptTime(out ulong value);
        public static double AwakeSeconds(){
            ulong t;
            if (!QueryUnbiasedInterruptTime(out t)) throw new InvalidOperationException();
            return t / 10000000.0;
        }
    }
}
"@
}

function Get-TrioResourceMedian([double[]]$Values) {
    if ($Values.Count -eq 0) { throw '缺少区间样本。' }
    $ordered=[double[]]$Values.Clone()
    [Array]::Sort($ordered)
    $half=[int][math]::Floor($ordered.Count / 2)
    if ($ordered.Count % 2) {return $ordered[$half]}
    return ($ordered[$half-1]+$ordered[$half])/2
}
function Get-TrioResourceP95([double[]]$Values) {
    $ordered=[double[]]$Values.Clone()
    [Array]::Sort($ordered)
    return $ordered[[int][math]::Ceiling($ordered.Length*.95)-1]
}
function Save-TrioReport($Report,$Path) {
    $Report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $Path -Encoding UTF8
}

$target=[Diagnostics.Process]::GetProcessById($ProcessId)
$exitCode=1
try {
    $identity=$target.MainModule.FileVersionInfo
    $started=$target.StartTime.ToUniversalTime()
    $image=Get-Item -LiteralPath $target.MainModule.FileName
    if ($identity.ProductName -ne '三小只同居屋' -or $identity.OriginalFilename -notmatch '^三小只同居屋-试住版(?:-v[\d.]+)?\.exe$' -or
        $identity.FileVersion -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw '请指定已运行的三小只同居屋试住版进程。' }
    $written=$image.LastWriteTimeUtc
    $created=$image.CreationTimeUtc
    $size=$image.Length
    if ($written -gt $started -or $created -gt $started) { throw '磁盘程序已在启动后更换，请确认实际运行版本。' }
    $procHandle=$target.Handle
    $cores=[TrioSoak.SystemInfo]::GetActiveProcessorCount(65535)
    if ($cores -lt 1) { throw '无法确定逻辑处理器数量。' }
    $out=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDir)
    [void][IO.Directory]::CreateDirectory($out)
    $prefix='soak-'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff')+'-'+$ProcessId
    $csv=Join-Path $out ($prefix+'.csv')
    $json=Join-Path $out ($prefix+'.json')
    $count=[int64][math]::Ceiling($DurationSeconds/[double]$IntervalSeconds)+1
    $limits=[ordered]@{privateMiB=32;gdi=20;user=20;handles=50}
    $report=[ordered]@{
        status='INCOMPLETE';reason='未完成采样';version=$identity.FileVersion
        processId=$ProcessId;logicalProcessors=$cores;startUtc=[DateTime]::UtcNow.ToString('o')
        requestedSeconds=$DurationSeconds;intervalSeconds=$IntervalSeconds;expectedSamples=$count
        samples=0;elapsedSeconds=0;meanCpuPercent=$null;p95CpuPercent=$null
        thresholds=[ordered]@{maxGrowth=$limits;meanCpuPercent=2;p95CpuPercent=5}
        windows=[ordered]@{};peaks=[ordered]@{}
    }
    Save-TrioReport $report $json
    $cpu=[Collections.Generic.List[double]]::new()
    $early=[Collections.Generic.List[object]]::new()
    $late=[Collections.Generic.List[object]]::new()
    $inv=[Globalization.CultureInfo]::InvariantCulture
    $writer=[IO.StreamWriter]::new($csv,$false,[Text.UTF8Encoding]::new($true))
    $failure='未能完成资源采样'
    try {
        $writer.AutoFlush=$true
        $writer.WriteLine('utc,elapsedSeconds,cpuPercent,privateMiB,workingSetMiB,gdi,user,handles')
        $startAwake=[TrioSoak.SystemInfo]::AwakeSeconds()
        $zero=[TrioSoak.SystemInfo]::GetTickCount64()
        $firstCpu=0.0
        $lastCpu=0.0
        $lastTime=0.0
        $firstTime=0.0
        for ($i=0L;$i -lt $count;$i++) {
            $due=[math]::Min([double]$DurationSeconds,[double]($i*$IntervalSeconds))
            do {
                $elapsed=([TrioSoak.SystemInfo]::GetTickCount64()-$zero)/1000.0
                if ($elapsed -ge ($due+$firstTime)) {break}
                Start-Sleep -Milliseconds ([int][math]::Ceiling([math]::Min(1000.0,($due+$firstTime-$elapsed)*1000)))
            } while ($true)
            if ($i -eq 0) { $firstTime=$elapsed }
            $report.elapsedSeconds=[math]::Round($elapsed-$firstTime,3)
            if ([math]::Abs($elapsed-([TrioSoak.SystemInfo]::AwakeSeconds()-$startAwake)) -gt .25) {
                $failure='发生系统睡眠，连续采样中断';break
            }
            if ($elapsed-$firstTime-$due -gt [math]::Min(5.0,$IntervalSeconds*.45)) {
                $failure='错过预定采样时间';break
            }
            $failure='目标进程退出、重启或不可访问'
            $target.Refresh()
            if ($target.HasExited -or $target.StartTime.ToUniversalTime() -ne $started) {break}
            $image.Refresh()
            if (!$image.Exists -or $image.Length -ne $size -or $image.LastWriteTimeUtc -ne $written -or $image.CreationTimeUtc -ne $created) {
                $failure='进程对应的版本文件已更换';break
            }
            $failure='一次或多次资源计数不可读'
            $cpuTime=$target.TotalProcessorTime.TotalSeconds
            $usage=''
            if ($i -eq 0) {$firstCpu=$cpuTime}
            else {
                if ($cpuTime -lt $lastCpu -or $elapsed -le $lastTime) {break}
                $u=100*($cpuTime-$lastCpu)/(($elapsed-$lastTime)*$cores)
                $cpu.Add($u)
                $usage=$u.ToString('F5',$inv)
            }
            $lastCpu=$cpuTime;$lastTime=$elapsed
            $m=[ordered]@{
                privateMiB=$target.PrivateMemorySize64/1MB
                workingSetMiB=$target.WorkingSet64/1MB
                gdi=[TrioSoak.SystemInfo]::GetGuiResources($procHandle,0)
                user=[TrioSoak.SystemInfo]::GetGuiResources($procHandle,1)
                handles=$target.HandleCount
            }
            if ($m.Values -contains 0 -or $target.HasExited) {break}
            foreach ($name in $m.Keys) {
                if ($m[$name] -gt $report.peaks[$name]) { $report.peaks[$name]=$m[$name] }
            }
            if ($due -ge 900 -and $due -lt 2700) {$early.Add([pscustomobject]$m)}
            if ($due -gt $DurationSeconds-1800) {$late.Add([pscustomobject]$m)}
            $writer.WriteLine((@([DateTime]::UtcNow.ToString('o'),($elapsed-$firstTime).ToString('F3',$inv),$usage,
                $m.privateMiB.ToString('F3',$inv),$m.workingSetMiB.ToString('F3',$inv),$m.gdi,$m.user,$m.handles) -join ','))
            $report.samples++
        }
        if ($cpu.Count) {
            $mean=100*($lastCpu-$firstCpu)/($cores*($lastTime-$firstTime))
            $p95=Get-TrioResourceP95 $cpu.ToArray()
            $report.meanCpuPercent=[math]::Round($mean,5)
            $report.p95CpuPercent=[math]::Round($p95,5)
        }
        if ($report.samples -ne $count) {
            $report.reason=$failure
        } elseif ($DurationSeconds -lt 86400) {
            $report.status='SHORT';$report.reason='仅完成短测，未通过 24 小时常驻验收';$exitCode=2
        } else {
            $failure='无法判定基线或末段统计值'
            $bad=[Collections.Generic.List[string]]::new()
            if ($mean -gt 2) {$bad.Add('CPU 均值')}
            if ($p95 -gt 5) {$bad.Add('CPU P95')}
            foreach ($name in @('privateMiB','workingSetMiB','gdi','user','handles')) {
                $a=Get-TrioResourceMedian ($early.ToArray().$name)
                $b=Get-TrioResourceMedian ($late.ToArray().$name)
                $report.windows[$name]=[ordered]@{baseline=$a;final=$b;growth=($b-$a)}
                if ($limits.Contains($name) -and $b-$a -gt $limits[$name]) {$bad.Add($name)}
            }
            if ($bad.Count) {
                $report.status='FAIL';$report.reason='超出阈值的指标为 '+($bad -join '、')
            } else {
                $report.status='PASS';$report.reason='24 小时连续采样及资源指标达标';$exitCode=0
            }
        }
    } catch {
        $report.status='INCOMPLETE';$report.reason=$failure
    } finally {
        $writer.Dispose()
        Save-TrioReport $report $json
    }
    Write-Output "$($report.status)  $($report.reason)  $($report.samples)/$count"
    Write-Output $json
    Write-Output $csv
} finally {
    $target.Dispose()
}
exit $exitCode
