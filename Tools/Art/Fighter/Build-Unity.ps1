param([Parameter(Mandatory)][string]$SyncedRun)
$ErrorActionPreference='Stop'
$root=git rev-parse --show-toplevel
if($root -ne 'C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff' -or (Get-Location).Path -ne $root.Replace('/','\')){ throw 'Run from the primary checkout' }
if($SyncedRun -notmatch '^\d{8}-\d{6}-\d{3}$'){throw 'Invalid sync id'}
. ./Tools/MirrorGuard.ps1
. ./Tools/VerificationAudio.ps1
$run=Get-Content "Logs/runs/$SyncedRun/run.json" -Raw | ConvertFrom-Json
$mirror=Resolve-TestMirror $run.mirror
if(!$run.passed -or !(Get-MirrorPool | Where-Object { $_.Path -eq $mirror -and $_.Purpose -eq 'review' -and $_.Ready })){ throw 'Needs a passing synchronized review mirror' }
$mutex=Get-MirrorMutexName $mirror
$lease=Enter-MirrorRun $mutex
$dest=Join-Path $mirror 'Assets/Emberdelve/Editor/FighterAssembly.cs'
$added=$false
try {
    Write-MirrorOwner $mutex 'Fighter isolated FBX build'
    Assert-MirrorIdle $mirror
    $folder='Assets/Emberdelve/Art/Models/Fighter'
    foreach ($file in Get-ChildItem -LiteralPath $folder -File | Where-Object { $_.Extension -in @('.fbx','.png') }){
        $test=Join-Path $mirror "$folder/$($file.Name)"
        if((Get-FileHash $file.FullName).Hash -ne (Get-FileHash $test).Hash){throw "Stale file $test"}
    }
    if ((Test-Path $dest) -or (Test-Path "$dest.meta")){throw 'Existing temporary builder'}
    Assert-NoRunnerLink (Split-Path -Parent $dest)
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FighterAssembly.cs') -Destination $dest
    $added=$true
    $id=Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    $dir=Resolve-VerificationOutput (Join-Path $mirror 'Logs/acceptance/fighter-build') $mirror
    $profile=Join-Path $dir "profile-$id"
    [IO.Directory]::CreateDirectory($profile) | Out-Null
    $cmd=@('-batchmode','-quit','-projectPath',('"' + $mirror + '"'),'-executeMethod','Emberdelve.EditorTools.FighterAssembly.Run','--ember-profile-dir',('"' + $profile + '"'),'-logFile',('"' + $dir + '/editor-'+$id+'.log"'))
    $cmd+=@(Get-VerificationAudioArguments)
    $proc=Start-Process -FilePath 'C:/Program Files/Unity/Hub/Editor/6000.2.5f1/Editor/Unity.exe' -WindowStyle Hidden -ArgumentList $cmd -PassThru
    $proc.WaitForExit()
    $proc.Refresh()
    $log=Join-Path $dir "editor-$id.log"
    if($proc.ExitCode -ne 0 -or (Get-Content "$dir/Report.txt" -Tail 1) -ne 'PASS'){
        Select-String -Path $log -Pattern 'error CS|Exception|FIGHTER |Aborting|error [A-Z]' | Select-Object -Last 12 | ForEach-Object {$_.Line}
        throw "Unity build failed, see $log"
    }
    $out=Join-Path $root "Logs/acceptance/fighter-2412/Unity-$id"
    [IO.Directory]::CreateDirectory($out)|Out-Null
    foreach($asset in 'Report.txt','Fighter.unitypackage','Idle_SwordShield.png','Guard_Hold.png','Attack_01.png','Crouch_Idle.png','Idle_SwordShield_FP.png','Guard_Hold_FP.png','Attack_01_FP.png','Crouch_Idle_FP.png'){
        Copy-Item -LiteralPath (Join-Path $dir $asset) -Destination $out
    }
    Write-Output $out
    Get-Content "$out/Report.txt" | Select-Object -Last 12
} finally {
    if($added){
        foreach($f in $dest,"$dest.meta"){if(Test-Path -LiteralPath $f){Remove-Item -LiteralPath $f}}
    }
    Remove-MirrorOwner $mutex
    Exit-MirrorRun $lease
}
