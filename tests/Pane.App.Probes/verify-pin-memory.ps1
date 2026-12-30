param([ValidateSet('jit','aot')][string]$Mode='aot')
$ErrorActionPreference='Stop'
. "$PSScriptRoot/../../src/Pane.App/scripts/common.ps1"
$prefix=New-Result 'pin-memory'
$process=$null
try {
    $process=Start-Pane $Mode $prefix $true
    Wait-Ready $process $prefix
    Send-Control $process $prefix 'memory-pin' 'memory-pin-result'
    $result=Get-Content -LiteralPath "$prefix.memory-pin-result" -Raw
    if ($result -ne 'ok') { throw $result }
    Send-Control $process $prefix 'memory-gc' 'memory-gc-result' 'managed'
    $after=Get-Content -LiteralPath "$prefix.memory-gc-result" -Tail 1
    foreach ($kind in 'pin','pixels','restored') {
        if ($after -notmatch ";$kind=0/1(;|$)") { throw $after }
    }
    Write-Output "PASS $after"
} finally { Stop-Pane $process $prefix }
