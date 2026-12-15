param([ValidatePattern('^[a-z0-9-]+$')][string]$Tag = 'pixelfx-20261209', [switch]$LowPoly, [string]$TorchAtlas, [switch]$ThirdPerson, [switch]$Voxel, [switch]$TorchAccents)

throw "DEFERRED: Pixelfx review ($Tag) needs interactive GameView and Recorder audio. No background capture with those inputs has been verified."

$ErrorActionPreference = 'Stop'
if ($Voxel -and !$ThirdPerson) { throw 'Pass -ThirdPerson with -Voxel.' }
if ($ThirdPerson -and !$TorchAtlas) { throw 'Pass -TorchAtlas with -ThirdPerson.' }
$root = (git rev-parse --show-toplevel).Trim()
if ($root -ne 'C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff') { throw "Unexpected source root $root" }
. (Join-Path $PSScriptRoot '../MirrorGuard.ps1')
$mirror = Resolve-TestMirror 'D:/DakaDaka_mirrors/review'
$leaseName = Get-MirrorMutexName $mirror
$lease = Enter-MirrorRun $leaseName 120
try {
    Write-MirrorOwner $leaseName "Pixelfx view recording $Tag"
    Assert-MirrorIdle $mirror
    if ($TorchAtlas -or $TorchAccents) { $scenes = @('Assets/DakaDakaLowPolyTest/LowPolyCrypt.unity') }
    else {
        $scenes = @('Assets/Emberdelve/Scenes/PixelfxPreview.unity')
        if ($LowPoly) { $scenes += 'Assets/DakaDakaLowPolyTest/LowPolyCrypt.unity' }
    }
    foreach ($scene in $scenes) {
        if ((Get-FileHash (Join-Path $root $scene)).Hash -ne (Get-FileHash (Join-Path $mirror $scene)).Hash) {
            throw "Synchronize $scene to the review mirror with Run-All.ps1 before recording."
        }
    }
    $output = Join-Path $mirror "Logs/acceptance/$Tag"
    if (Test-Path -LiteralPath $output) { throw "Recording already exists at $output" }
    New-Item -ItemType Directory -Path $output | Out-Null
    $helper = Join-Path $mirror 'Assets/Editor/PixelFxPlayReview.cs'
    New-Item -ItemType Directory -Path (Split-Path $helper -Parent) -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PixelFxPlayReview.cs') -Destination $helper
    $args = @('-projectPath', ('"'+$mirror+'"'), '-executeMethod', 'PixelFxPlayReview.Run',
        '--ember-profile-dir', ('"'+$output+'/profile"'), '-logFile', ('"'+$output+'/editor.log"'))
    if ($TorchAtlas) {
        foreach ($asset in @('torch-flame.png', 'torch-flame.json', 'LICENSE.txt')) {
            Copy-Item -LiteralPath (Join-Path $TorchAtlas $asset) -Destination $output
        }
        if ($Voxel) { $args += '-pixelFxVoxel' }
        if ($ThirdPerson) { $args += '-pixelFxThirdPerson' }
        else { $args += '-pixelFxTorch' }
    } elseif ($TorchAccents) { $args += '-pixelFxTorchAccents' }
    elseif ($LowPoly) { $args += '-pixelFxLowPoly' }
    $previousTestKit = $env:DAKADAKA_TESTKIT
    try {
        $env:DAKADAKA_TESTKIT = 'off'
    } finally { $env:DAKADAKA_TESTKIT = $previousTestKit }
    Write-Output "Owned review Editor PID $($editor.Id). Evidence $output"
    while (!$editor.WaitForExit(2000)) { }
    $editor.Refresh()
    Assert-MirrorIdle $mirror
    if ($editor.ExitCode -ne 0) { throw "Review exit $($editor.ExitCode). See $output" }
    $target = Join-Path $root "Logs/acceptance/$Tag"
    New-Item -ItemType Directory -Path $target -Force | Out-Null
    Get-ChildItem -LiteralPath $output -File | Copy-Item -Destination $target
    Get-Content -LiteralPath (Join-Path $target 'result.txt')
}
finally {
    Remove-MirrorOwner $leaseName
    Exit-MirrorRun $lease
}
