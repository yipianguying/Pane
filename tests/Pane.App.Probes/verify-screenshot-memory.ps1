param(
    [ValidateSet('jit','aot')][string]$Mode = 'aot',
    [ValidateSet('only','esc','store','clip','marks','pin')][string]$Scenario = 'only',
    [int]$Count = 30,
    [int]$Rounds = 1,
    [int]$DelayMs = 350,
    [int]$Idle1Sec = 15,
    [int]$Idle2Sec = 60,
    [switch]$ExpireMemo,
    [switch]$PostEdits,
    [int]$Cores = 0,
    [switch]$HiddenChild,
    [string]$ReportPath = ''
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
Set-Location $repo

Add-Type -TypeDefinition @"
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
public static class ScreenshotProbeDesktop {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO { public int cb; public string lpReserved, lpDesktop, lpTitle; public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags; public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError; }
    [StructLayout(LayoutKind.Sequential)]
    struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktopW(string name, IntPtr dev, IntPtr mode, uint flags, uint access, IntPtr sa);
    [DllImport("user32.dll", SetLastError = true)] static extern bool CloseDesktop(IntPtr desk);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessW(string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, uint code);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    public static int Run(string exe, string[] args, string cwd, uint timeoutMs) {
        string name = "PaneShot-" + Guid.NewGuid().ToString("N").Substring(0, 12);
        IntPtr desk = CreateDesktopW(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000u, IntPtr.Zero);
        if (desk == IntPtr.Zero) throw new Win32Exception();
        try {
            var sb = new StringBuilder();
            sb.Append('"').Append(exe).Append('"');
            foreach (var a in args) {
                sb.Append(' ');
                if (a.IndexOfAny(new[] { ' ', '\t', '"' }) >= 0) sb.Append('"').Append(a.Replace("\"", "\\\"")).Append('"');
                else sb.Append(a);
            }
            var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = name };
            if (!CreateProcessW(exe, sb, IntPtr.Zero, IntPtr.Zero, false, 0x08000000u, IntPtr.Zero, cwd, ref si, out var pi))
                throw new Win32Exception();
            try {
                uint wait = WaitForSingleObject(pi.hProcess, timeoutMs);
                if (wait != 0) { TerminateProcess(pi.hProcess, 97); return 97; }
                GetExitCodeProcess(pi.hProcess, out uint code);
                return (int)code;
            } finally { CloseHandle(pi.hThread); CloseHandle(pi.hProcess); }
        } finally { CloseDesktop(desk); }
    }
}
"@

. "$repo/src/Pane.App/scripts/common.ps1"

if (-not $HiddenChild) {
    if (-not $ReportPath) {
        $ReportPath = (New-Result "screenshot-memory-$Mode-$Scenario") + '.log'
    }
    $argsList = @('-NoProfile','-ExecutionPolicy','Bypass','-File',$PSCommandPath,'-Mode',$Mode,'-Scenario',$Scenario,'-Count',$Count,'-Rounds',$Rounds,'-DelayMs',$DelayMs,'-Idle1Sec',$Idle1Sec,'-Idle2Sec',$Idle2Sec,'-Cores',$Cores,'-ReportPath',$ReportPath,'-HiddenChild')
    if ($ExpireMemo) { $argsList += '-ExpireMemo' }
    if ($PostEdits) { $argsList += '-PostEdits' }
    $perRoundMs = ($Count * 3500) + ([Math]::Max($Idle1Sec, $Idle2Sec) * 1000) + 90000
    $timeout = [uint32][Math]::Max(240000, ($Rounds * $perRoundMs) + 60000)
    $code = [ScreenshotProbeDesktop]::Run((Get-Command pwsh.exe).Source, $argsList, $repo, $timeout)
    if (Test-Path -LiteralPath $ReportPath) { Get-Content -LiteralPath $ReportPath }
    if ($code -eq 97) { throw "隐藏桌面回归探针超时（${timeout}ms），不计为通过" }
    if ($code -ne 0) { throw "隐藏桌面回归探针失败，退出码 $code" }
    exit 0
}

$prefix = $ReportPath -replace '\.log$',''
$process = $null
try {
    $process = Start-Pane $Mode $prefix $true
    if ($Cores -gt 0) { $process.ProcessorAffinity = [IntPtr]((1 -shl $Cores) - 1) }
    Wait-Ready $process $prefix
    $binDir = if ($env:PANE_BIN_DIR) { $env:PANE_BIN_DIR } else { Join-Path $repo 'src/Pane.App/bin' }
    "bin=$binDir mode=$Mode scenario=$Scenario count=$Count rounds=$Rounds cores=$Cores pid=$($process.Id)" | Set-Content -LiteralPath $ReportPath

    function Get-PwsMiB {
        $process.Refresh()
        return (Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter "IDProcess=$($process.Id)").WorkingSetPrivate / 1MB
    }

    function Sample([string]$stage) {
        $process.Refresh()
        $pws = (Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter "IDProcess=$($process.Id)").WorkingSetPrivate / 1MB
        Send-Control $process $prefix 'screenshot-memory-status' 'screenshot-memory-status-result' '' 20
        $st = (Get-Content -LiteralPath "$prefix.screenshot-memory-status-result" -Raw).Trim()
        $line = "$stage ws={0:F2} pws={1:F2} private={2:F2} handles={3} {4}" -f ($process.WorkingSet64/1MB),$pws,($process.PrivateMemorySize64/1MB),$process.HandleCount,$st
        $line | Add-Content -LiteralPath $ReportPath
        return [pscustomobject]@{ Stage=$stage; Pws=$pws; Status=$st }
    }

    Start-Sleep -Seconds 13
    $ready = Sample 'ready'
    $milestones = @(1, 4, 8, 12, 20, 30)
    $roundIdlePws = @()
    $overallPeak = 0.0
    $overallPeakAt = ''

    for ($r = 1; $r -le $Rounds; $r++) {
        $roundPeak = 0.0
        $roundPeakShot = 0
        for ($n = 1; $n -le $Count; $n++) {
            Send-Control $process $prefix 'screenshot-memory-shot' 'screenshot-memory-shot-result' $Scenario 25
            $res = (Get-Content -LiteralPath "$prefix.screenshot-memory-shot-result" -Raw).Trim()
            if ($res -notlike 'ok*') { throw "round $r shot $n failed: $res" }
            $pws = Get-PwsMiB
            if ($pws -gt $roundPeak) { $roundPeak = $pws; $roundPeakShot = $n }
            if ($pws -gt $overallPeak) { $overallPeak = $pws; $overallPeakAt = "r${r}s${n}" }
            if ($milestones -contains $n -or $n -eq $Count) {
                "r${r}_shot$n $res" | Add-Content -LiteralPath $ReportPath
                $null = Sample "r${r}_after$n"
            }
            if ($DelayMs -gt 0) { Start-Sleep -Milliseconds $DelayMs }
        }
        "r${r}_peak pws={0:F2} at shot {1}" -f $roundPeak, $roundPeakShot | Add-Content -LiteralPath $ReportPath
        if ($Idle1Sec -gt 0) {
            Start-Sleep -Seconds $Idle1Sec
            $idle1 = Sample "r${r}_idle${Idle1Sec}s"
            $roundIdlePws += $idle1.Pws
        }
        if ($r -eq $Rounds -and $Idle2Sec -gt $Idle1Sec) {
            Start-Sleep -Seconds ($Idle2Sec - $Idle1Sec)
            $idle2 = Sample "r${r}_idle${Idle2Sec}s"
        }
    }

    $lastIdle = if ($Idle2Sec -gt $Idle1Sec) { $idle2 } else { $idle1 }

    # 核心断言：空闲后所有已关闭截图的宿主、会话、帧、显示器与整屏像素必须归零。
    foreach ($kind in 'host','session','frame','monitor','pixels') {
        if ($lastIdle.Status -notmatch ";$kind=0/\d+(;|$)") {
            throw "空闲后 $kind 未归零：$($lastIdle.Status)"
        }
    }
    if ($Scenario -ne 'esc') {
        if ($lastIdle.Status -notmatch ';memo=1/\d+\[\d+\](;|$)') {
            throw "10 分钟恢复期内应保留最近 1 份 memo：$($lastIdle.Status)"
        }
    }
    if ($Rounds -ge 3) {
        $drift = $roundIdlePws[-1] - $roundIdlePws[0]
        "multi_round_drift={0:F2} MiB (r1={1:F2}, r{2}={3:F2})" -f $drift, $roundIdlePws[0], $Rounds, $roundIdlePws[-1] | Add-Content -LiteralPath $ReportPath
        if ($drift -gt 20.0) { throw "多轮空闲内存持续漂移：+$($drift.ToString('F2')) MiB" }
    }

    if ($ExpireMemo) {
        Send-Control $process $prefix 'screenshot-memory-expire' 'screenshot-memory-expired' '' 15
        Start-Sleep -Seconds 14
        $afterExpire = Sample 'after_expire'
        if ($Scenario -ne 'esc' -and $afterExpire.Status -notmatch ';memo=0/\d+(;|$)') {
            throw "模拟 10 分钟到期后 memo 未释放：$($afterExpire.Status)"
        }
        if ($Scenario -eq 'pin' -and $afterExpire.Status -notmatch ';pin=0/\d+(;|$)') {
            throw "贴图恢复期结束后 pin 未释放：$($afterExpire.Status)"
        }
    }

    Send-Control $process $prefix 'screenshot-memory-gc' 'screenshot-memory-gc-result' 'keep' 25
    Get-Content -LiteralPath "$prefix.screenshot-memory-gc-result" | Add-Content -LiteralPath $ReportPath
    $afterGc = Sample 'after_gc'

    if ($PostEdits) {
        Send-Control $process $prefix 'screenshot-post-edits' 'screenshot-post-edits-result' '' 40
        $editRes = (Get-Content -LiteralPath "$prefix.screenshot-post-edits-result" -Raw).Trim()
        "post_edits $editRes" | Add-Content -LiteralPath $ReportPath
        if ($editRes -notlike 'PASS*') { throw "截图后立即输入验证失败：$editRes" }
    }

    $idleDelta = $lastIdle.Pws - $ready.Pws
    if ($idleDelta -gt 45.0) {
        throw "空闲私有工作集增量过高：+$($idleDelta.ToString('F2')) MiB (ready=$($ready.Pws.ToString('F2')), idle=$($lastIdle.Pws.ToString('F2')))"
    }
    "PASS readyPws={0:F2} peakPws={1:F2}({2}) idlePws={3:F2} idleDelta={4:F2} afterGcPws={5:F2}" -f $ready.Pws, $overallPeak, $overallPeakAt, $lastIdle.Pws, $idleDelta, $afterGc.Pws | Add-Content -LiteralPath $ReportPath
} catch {
    "ERROR: $($_ | Out-String)" | Add-Content -LiteralPath $ReportPath
    throw
} finally {
    Stop-Pane $process $prefix
}
