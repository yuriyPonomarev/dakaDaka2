# Optional interactive Windows Player launcher. Use the tested D3D11 threading mode,
# save profile, audio and network defaults. No persistent or system-wide scheduling changes.
param(
    [string]$PlayerPath = (Join-Path $PSScriptRoot 'EmberdelveNet.exe'),
    [switch]$Ecs5
)
$ErrorActionPreference = 'Stop'

function Get-DakaPerformanceMask {
    # SYSTEM_CPU_SET_INFORMATION is a sequence of variable-length records.
    # Fall back to the inherited mask on uniform CPUs, multiple groups or reserved CPUs.
    if ([IntPtr]::Size -ne 8) { return 0L }
    if (-not ('Daka.CpuSets' -as [type])) {
        Add-Type -Namespace Daka -Name CpuSets -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("kernel32.dll")]
public static extern bool GetSystemCpuSetInformation(
    [System.Runtime.InteropServices.Out] byte[] info, uint size, out uint used,
    System.IntPtr process, uint flags);
'@
    }
    [uint32]$size = 0
    $null = [Daka.CpuSets]::GetSystemCpuSetInformation($null, 0, [ref]$size, [IntPtr]::Zero, 0)
    if (!$size) { return 0L }
    $data = New-Object byte[] $size
    if (![Daka.CpuSets]::GetSystemCpuSetInformation($data, $size, [ref]$size, [IntPtr]::Zero, 0)) { return 0L }
    $masks = @{}
    for ($i = 0; $i -lt $size; $i += $length) {
        $length = [BitConverter]::ToUInt32($data, $i)
        if ($length -lt 20 -or $i + $length -gt $size) { return 0L }
        if ([BitConverter]::ToUInt32($data, $i + 4) -ne 0) { continue }
        if ([BitConverter]::ToUInt16($data, $i + 12) -ne 0 -or ($data[$i + 19] -band 2)) { return 0L }
        $logical = $data[$i + 14]
        $class = [int]$data[$i + 18]
        $masks[$class] = [long]$masks[$class] -bor (1L -shl $logical)
    }
    if ($masks.Count -lt 2) { return 0L }
    $fastest = ($masks.Keys | Measure-Object -Maximum).Maximum
    return $masks[[int]$fastest]
}

function Set-DakaPerformanceMask([System.Diagnostics.Process]$Game, [long]$Mask) {
    if (!$Mask) { return }
    try {
        $allowed = $Game.ProcessorAffinity.ToInt64()
        if (($allowed -band $Mask) -eq $Mask) { $Game.ProcessorAffinity = [IntPtr]$Mask }
    } catch { Write-Warning $_.Exception.Message }
}

# The test harness can use the same functions on its own hidden player.
if ($MyInvocation.InvocationName -eq '.') { return }
$mask = 0L
try { $mask = Get-DakaPerformanceMask } catch { Write-Warning $_.Exception.Message }
$exe = Get-Item -LiteralPath $PlayerPath
if ($exe.Name -ne 'EmberdelveNet.exe' -or !(Test-Path -LiteralPath (Join-Path $exe.DirectoryName 'EmberdelveNet_Data/boot.config'))) {
    throw 'Select the EmberdelveNet.exe in a Windows Player build.'
}
# Manual play only. Do not locate or alter any other running player.
# Match the Windows build. Legacy Graphics Jobs leaked particle geometry jobs on 6000.2.5f1.
$options = @('-force-d3d11','-force-gfx-mt')
if ($Ecs5) {
    $gameProfile = Join-Path $exe.DirectoryName 'ECS-TestProfile'
    [void][IO.Directory]::CreateDirectory($gameProfile)
    $options += @('-job-worker-count','5','-ember-ecs-raid','--ember-profile-dir',('"'+$gameProfile+'"'))
}
$game = Start-Process -FilePath $exe.FullName -WorkingDirectory $exe.DirectoryName -PassThru -ArgumentList $options
try {
    if ($Ecs5) {
        try { $game.PriorityClass = [Diagnostics.ProcessPriorityClass]::AboveNormal }
        catch { Write-Warning $_.Exception.Message }
    }
    Set-DakaPerformanceMask $game $mask
} finally { $game.Dispose() }
