#requires -Version 5.1
# 解压后按需运行一次。支持先用 -WhatIf 查看目标路径。
[CmdletBinding(SupportsShouldProcess=$true,ConfirmImpact='High')]
param()

$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot '三小只同居屋-试住版.exe'
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) {
    throw '未找到同目录的「三小只同居屋-试住版.exe」。请将完整压缩包解压到准备长期保留的文件夹。'
}
$desktop = [Environment]::GetFolderPath([Environment+SpecialFolder]::DesktopDirectory)
if ([string]::IsNullOrWhiteSpace($desktop) -or !(Test-Path -LiteralPath $desktop -PathType Container)) {
    throw '找不到当前用户的桌面文件夹。请确认系统桌面可用。'
}
$link = Join-Path $desktop '三小只同居屋.lnk'
if (Test-Path -LiteralPath $link) {
    throw '桌面已有同名项目，已保留原文件。需要更新时，请先将旧快捷方式改名。'
}
if (!$PSCmdlet.ShouldProcess($link,'创建快捷方式并在双击时打开同居屋')) {return}

# Save to a unique .lnk, verify the shell round trip, then publish with
# File.Move's no-overwrite guarantee, even if another copy ran concurrently.
$pending = Join-Path $desktop ('TrioNest-'+[Guid]::NewGuid().ToString('N')+'.lnk')
$shell = $draft = $check = $null
try {
    $shell = New-Object -ComObject WScript.Shell
    $draft = $shell.CreateShortcut($pending)
    $draft.TargetPath = $exe
    $draft.WorkingDirectory = $PSScriptRoot
    $draft.Arguments = '--open-home'
    $draft.Description = '打开三小只同居屋，看看室友们在做什么'
    $draft.Save()
    $check = $shell.CreateShortcut($pending)
    if ($check.TargetPath -ne $exe -or $check.Arguments -cne '--open-home') {
        throw 'Windows 未能准确保存程序路径或启动参数。'
    }
    [IO.File]::Move($pending,$link)
    Write-Output "已创建桌面快捷方式「三小只同居屋」。双击即可打开客厅。"
} finally {
    foreach ($item in @($check,$draft,$shell)) {
        if ($null -ne $item) {[void][Runtime.InteropServices.Marshal]::ReleaseComObject($item)}
    }
    if ([IO.File]::Exists($pending)) {[IO.File]::Delete($pending)}
}
