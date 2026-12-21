param([ValidateSet('jit','aot')][string]$Mode='aot',[int]$Cores=2)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/../../src/Pane.App/scripts/common.ps1"
$prefix=New-Result 'dialog-edits'
$process=$null
try {
    $process=Start-Pane $Mode $prefix $true
    if ($Cores -gt 0) { $process.ProcessorAffinity=[IntPtr]((1 -shl $Cores) - 1) }
    Wait-Ready $process $prefix
    Send-Control $process $prefix 'dialog-edits' 'dialog-edits-result'
    Get-Content -LiteralPath "$prefix.dialog-edits-result"
} finally { Stop-Pane $process $prefix }
