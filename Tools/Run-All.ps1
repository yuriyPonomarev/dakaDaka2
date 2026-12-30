[CmdletBinding()]
param(
    [string]$Set='fast',
    [switch]$EditMode,
    [switch]$Build,
    [switch]$Release,
    [switch]$MeasureReleaseBuild,
    [switch]$RaidSample,
    [switch]$NoSync,
    [switch]$SkipGates,
    [switch]$NoBuildCache,
    [string]$SelectionPlan,
    [string]$Mirror='',
    [ValidateSet('tests','additional','review')][string]$Purpose='tests',
    [ValidateRange(0,86400)][int]$MirrorWaitSeconds=1800,
    [string]$UnityExe='C:\Program Files\Unity\Hub\Editor\6000.2.5f1\Editor\Unity.exe',
    [ValidateRange(60,86400)][int]$TimeoutSeconds=7200,
    [ValidatePattern('\A[A-Za-z_][A-Za-z0-9_.]*(;[A-Za-z_][A-Za-z0-9_.]*)*\z')][string]$EditModeFilter='Emberdelve',
    [string]$PlayableOutput,
    [switch]$EnableAudio,
    [switch]$NoClean
)
# Runs gates (one batch Unity on the CI mirror), optional EditMode tests and optional playable build.
# Usage: Tools\Run-All.ps1 [-Set fast|combat|net|visual|all|Gate1,Gate2] [-EditMode] [-Build] [-NoSync] [-Mirror <pool mirror>] [-Purpose tests|review]
# Without -Mirror the first free mirror of the pool is used (Tools/MirrorGuard.ps1, Logs/local-testing/mirror-pool.json); named sets,
# Net* gates and timed Release builds always take the primary ..\DakaDaka_ci. Ordinary builds prefer tests mirrors.
# A busy pool queues for -MirrorWaitSeconds (30 min).
# Once a day per mirror, holding it, old verification artifacts go by Tools/Clean-Artifacts.ps1 (AGENTS.md "Verification
# artifacts"); its list goes to <run>\clean.log. -NoClean skips that.
$ErrorActionPreference='Stop'
if($RaidSample -and (!$Release -or !$NoBuildCache -or $MeasureReleaseBuild -or !$PlayableOutput)){throw '-RaidSample needs a separate -PlayableOutput and -Build -Release -NoBuildCache without -MeasureReleaseBuild'}
if($Release -and !$Build){throw '-Release requires -Build'}
if($MeasureReleaseBuild -and (!$Release -or !$NoBuildCache)){throw '-MeasureReleaseBuild requires -Build -Release -NoBuildCache'}
if($SkipGates -and !$EditMode -and !$Build){throw '-SkipGates requires -EditMode or -Build'}
if($SkipGates){$Set='none'}
if($PSBoundParameters.ContainsKey('EditModeFilter') -and !$EditMode){throw '-EditModeFilter requires -EditMode'}
$env:EMBER_BUILD_CACHE=if($NoBuildCache){'0'}else{'1'}
$sw=[Diagnostics.Stopwatch]::StartNew()
$phaseClock=[Diagnostics.Stopwatch]::StartNew()
$phaseSeconds=[ordered]@{}
function Complete-RunPhase([string]$Name) {
    $phaseSeconds[$Name]=[Math]::Round($phaseClock.Elapsed.TotalSeconds,2)
    $phaseClock.Restart()
}
$main=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
. (Join-Path $PSScriptRoot 'MirrorGuard.ps1')
. (Join-Path $PSScriptRoot 'VerificationAudio.ps1')
if ($Build -and $Purpose -eq 'review') { throw 'REFUSED: the review mirror is not a build project' }
# Keep unsynchronized builds on their historical project unless explicitly pinned.
$needsPrimary = $MeasureReleaseBuild -or ($Build -and $NoSync -and !$Mirror) -or (!$SkipGates -and !(Test-PoolableGateSet $Set))
if ($Mirror) {
    $ci = if ($Build) { Resolve-PlayerBuildMirror $Mirror } else { Resolve-TestMirror $Mirror }
    if ($needsPrimary -and $ci -ine (Get-PrimaryMirror)) { throw 'REFUSED: named gate sets, network gates and timed Release builds run on the primary mirror ' + (Get-PrimaryMirror) }
} else {
    $null = Resolve-TestMirror (Get-PrimaryMirror)
    $ci = $null
}
if ($PlayableOutput) {
    if (!$Build -or ![IO.Path]::IsPathRooted($PlayableOutput) -or [IO.Path]::GetExtension($PlayableOutput) -ne '.exe') {
        throw 'Expected -Build and an absolute output .exe path'
    }
    $destination = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($PlayableOutput))
    $workspace = [IO.Directory]::GetParent($main).FullName
    $builds = Join-Path $main 'Builds'
    if ($destination -eq [IO.Path]::GetPathRoot($destination) -or $destination -eq $workspace -or
        $workspace.StartsWith($destination.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -or
        ($destination.StartsWith($workspace + '\', [StringComparison]::OrdinalIgnoreCase) -and
         $destination -ne $builds -and !$destination.StartsWith($builds + '\', [StringComparison]::OrdinalIgnoreCase))) {
        throw 'REFUSED: choose a build output directory. Inside this workspace use the primary Builds folder.'
    }
    foreach ($entry in Get-MirrorPool) {
        if ((Test-PathInside $destination $entry.Path) -or (Test-PathInside $entry.Path $destination)) {
            throw 'REFUSED: choose a build output directory outside the mirror pool'
        }
    }
    Assert-NoRunnerLink $destination
}
if (!$NoSync) {
    & python -B (Join-Path $PSScriptRoot 'Architecture/check_layers.py')
    if ($LASTEXITCODE -ne 0) { throw 'ECS layer check failed before mirror sync' }
}
Complete-RunPhase 'preflight'
if ($ci) {
    $leaseName = Get-MirrorMutexName $ci
    $lease = Enter-MirrorRun $leaseName $MirrorWaitSeconds
} else {
    $pick = Enter-FreeMirrorRun $(if ($needsPrimary) { 'primary' } else { $Purpose }) $MirrorWaitSeconds -ForBuild:$Build
    $ci = Resolve-TestMirror $pick.Mirror
    $lease = $pick.Mutex
    $leaseName = $pick.MutexName
}
Complete-RunPhase 'mirrorWait'
Write-MirrorOwner $leaseName ('Run-All -Set ' + $Set + $(if ($EditMode) { ' -EditMode -EditModeFilter ' + $EditModeFilter } else { '' }) + $(if ($Build) { ' -Build' } else { '' }))
Write-Output ('MIRROR ' + $ci)
$previousRaidAi = $env:EMBER_RAID_AI
$env:EMBER_RAID_AI = 'on'
Write-Output 'Verification AI override: on (normal raid population)'
$previousLootSearch = $env:EMBER_LOOT_SEARCH
$env:EMBER_LOOT_SEARCH = 'off'
Write-Output 'Verification loot search: off (containers open fully at once; the search has its own tests)'
try {
Assert-MirrorIdle $ci
if(!(Test-Path -LiteralPath $UnityExe -PathType Leaf)){Write-Output 'REFUSED: Unity executable missing'; exit 1}

# --- refuse if another tester owns the mirror
$statusPath=Join-Path $main 'Logs\local-testing\status.json'
if(Test-Path -LiteralPath $statusPath){
    $st=$null
    try{$st=Get-Content -LiteralPath $statusPath -Raw | ConvertFrom-Json}catch{$st=$null}
    if($st -and ([string]$st.state) -eq 'running'){Write-Output ('REFUSED: ' + $statusPath + ' says state=running (another tester owns the mirror)'); exit 1}
}

# Mirror leases are independent. Two runners can choose the same millisecond.
for ($attempt = 0; ; $attempt++) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    $outDir = Resolve-VerificationOutput (Join-Path $main ('Logs\runs\' + $stamp)) $ci
    try {
        New-Item -ItemType Directory -Path $outDir -ErrorAction Stop | Out-Null
        break
    } catch {
        if ($attempt -ge 5 -or !(Test-Path -LiteralPath $outDir -PathType Container)) { throw }
        Start-Sleep -Milliseconds 16
    }
}
$gatesOut=Join-Path $outDir 'gates'
if($SelectionPlan){Copy-Item -LiteralPath $SelectionPlan -Destination (Join-Path $outDir 'selection-plan.json')}
Write-Output ('BUILD CACHE '+$env:EMBER_BUILD_CACHE)
if(!$NoClean){
    try{
        $cleanLog=Join-Path $outDir 'clean.log'
        & (Join-Path $PSScriptRoot 'Clean-Artifacts.ps1') -Mirror $ci -Main -Daily -Apply *>&1 | Out-File -LiteralPath $cleanLog -Encoding utf8
        $last=Get-Content -LiteralPath $cleanLog -Tail 1
        if($last -and $last -notmatch ' 0,00 GB in 0 items| 0\.00 GB in 0 items'){Write-Output $last}
    }catch{Write-Output ('CLEAN skipped: ' + $_.Exception.Message)}
}
$lines=New-Object System.Collections.Generic.List[string]
$lines.Add('MIRROR ' + $ci)
$allPassed=$true

function Invoke-Unity([string[]]$UnityArgs,[int]$Limit){
    Assert-MirrorIdle $ci
    $p=Start-Process -FilePath $UnityExe -ArgumentList $UnityArgs -PassThru -WindowStyle Hidden
    $null=$p.Handle
    $t0=[DateTime]::UtcNow
    $timedOut=$false
    while(!$p.WaitForExit(2000)){
        if(([DateTime]::UtcNow-$t0).TotalSeconds -gt $Limit){
            $timedOut=$true
            Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
            $p.WaitForExit()
            break
        }
    }
    $p.Refresh()
    return [pscustomobject]@{ExitCode=$p.ExitCode;TimedOut=$timedOut}
}

Complete-RunPhase 'setup'
# --- sync main -> mirror
if(!$NoSync){
    Write-Output ('SYNC ' + $main + ' -> ' + $ci)
    $syncLog=Join-Path $outDir 'sync.log'
    & robocopy $main $ci /MIR /XJ /XD Library Temp Logs Builds UserSettings obj .git .vs "$main\SourceArt\LocalOnly" "$main\Archive\LocalOnly" "$main\Tools\LocalOnly" "$main\Tools\External\LocalOnly" /XF *.csproj *.sln *.user *.suo | Out-File -LiteralPath $syncLog -Encoding ascii
    if($LASTEXITCODE -ge 8){Write-Output ('FAIL: robocopy main sync exit ' + $LASTEXITCODE + ' (see ' + $syncLog + ')'); exit 1}
    $assets=Join-Path $main 'Logs\v2_assets'
    if(Test-Path -LiteralPath $assets){
        $mirrorAssets = Join-Path $ci 'Logs\v2_assets'
        Assert-NoRunnerLink $assets
        Assert-NoRunnerLink $mirrorAssets
        & robocopy $assets $mirrorAssets /MIR /XJ | Out-File -LiteralPath $syncLog -Encoding ascii -Append
        if($LASTEXITCODE -ge 8){Write-Output ('FAIL: robocopy v2_assets exit ' + $LASTEXITCODE); exit 1}
    }
}elseif(!(Test-Path -LiteralPath (Join-Path $ci 'Assets'))){Write-Output 'REFUSED: -NoSync but mirror has no Assets'; exit 1}

Complete-RunPhase 'sync'
# --- EditMode tests
$compileFailed=$false
$editSummary=$null
if($EditMode){
    $edOut=Join-Path $outDir 'editmode'
    Write-Output ('EDITMODE ' + $EditModeFilter)
    $edScript=Join-Path $PSScriptRoot 'Run-EmberdelveEditModeTests.ps1'
    & $edScript -ProjectPath $ci -TestFilter $EditModeFilter -UnityExe $UnityExe -OutputDirectory $edOut -EnableAudio:$EnableAudio | Out-Null
    $edExit=$LASTEXITCODE
    $edJson=Join-Path $edOut 'summary.json'
    if(Test-Path -LiteralPath $edJson){
        $e=Get-Content -LiteralPath $edJson -Raw | ConvertFrom-Json
        $compileFailed=[bool]$e.compileFailed
        $editSummary=[pscustomobject]@{passed=[bool]$e.passed;tests=[int]$e.tests;failed=[int]$e.failed;filter=$e.filter;nunitSeconds=$e.nunitSeconds;summary=$edJson}
        $word='FAIL'; if($e.passed){$word='PASS'}
        $lines.Add($word + ' EditMode tests=' + $e.tests + ' failed=' + $e.failed + ' ' + $e.elapsedSeconds + 's')
        $lines.Add('  filter=' + $e.filter + ' NUnit seconds=' + $e.nunitSeconds)
        foreach($pr in @($e.problems | Select-Object -First 3)){$lines.Add('  ' + $pr)}
        if(!$e.passed){$allPassed=$false}
    }else{
        $editSummary=[pscustomobject]@{passed=$false;tests=0;failed=0;summary=$null}
        $lines.Add('FAIL EditMode no summary produced (exit ' + $edExit + ')')
        $allPassed=$false
    }
    Complete-RunPhase 'editMode'
}

# --- gates: ONE batch Unity process
$gatesSummary=$null
$cacheEvents=@()
if(!$SkipGates -and $compileFailed){
    $lines.Add('SKIP gates: Editor compilation failed in EditMode')
}elseif(!$SkipGates){
    $gatesSummary=Join-Path $gatesOut 'summary.json'
    New-Item -ItemType Directory -Path $gatesOut -Force | Out-Null
    $unityLog=Join-Path $gatesOut 'unity.log'
    Write-Output ('GATES set=' + $Set)
    $gateArgs=@('-batchmode','-nographics','-projectPath',('"' + $ci + '"'),'-executeMethod','Emberdelve.EditorTools.EmberdelveGateSuite.RunFromCommandLine','-emberGates',('"' + $Set + '"'),'-emberOut',('"' + $gatesOut + '"'),'-logFile',('"' + $unityLog + '"'))
    # The inventory fixture enters Play mode with a URP camera. The null graphics
    # device cannot allocate the integer attachment used by the render graph.
    if (($Set -split ',') -contains 'RuntimeSmokeTest.RunInventoryUiFlow') {
        $gateArgs = @($gateArgs | Where-Object { $_ -ne '-nographics' })
    }
    $gateArgs += @(Get-VerificationAudioArguments -EnableAudio:$EnableAudio)
    $g=Invoke-Unity $gateArgs $TimeoutSeconds
    $gatesPassed=$false
    if(Test-Path -LiteralPath $gatesSummary){
        $gj=Get-Content -LiteralPath $gatesSummary -Raw | ConvertFrom-Json
        $gatesPassed=([bool]$gj.passed -and $g.ExitCode -eq 0 -and !$g.TimedOut)
        $gtxt=Join-Path $gatesOut 'summary.txt'
        if(Test-Path -LiteralPath $gtxt){foreach($l in (Get-Content -LiteralPath $gtxt)){$lines.Add($l)}}
    }else{
        $lines.Add('FAIL gates: no summary.json produced (exit ' + $g.ExitCode + ' timedOut=' + $g.TimedOut + ', see ' + $unityLog + ')')
    }
    if($g.TimedOut){$lines.Add('FAIL gates: whole batch timed out after ' + $TimeoutSeconds + 's')}
    if(!$gatesPassed){$allPassed=$false}
    if(Test-Path -LiteralPath $unityLog){
        # Unity or an indexing process may still hold the log while final metadata is collected.
        # Cache diagnostics are optional; they must not discard the gate's recorded verdict.
        $cacheReader=$null
        try {
            $cacheStream=[IO.File]::Open($unityLog,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
            $cacheReader=New-Object IO.StreamReader($cacheStream)
            $cacheEvents=@(while(($cacheLine=$cacheReader.ReadLine()) -ne $null){
                if($cacheLine.StartsWith('[Emberdelve][BuildCache] ')){$cacheLine}
                if(!$gatesPassed -and $cacheLine -match 'error CS\d+:'){$compileFailed=$true}
            })
        }catch [IO.IOException]{
            $lines.Add('WARN optional build-cache log metadata unavailable: ' + $_.Exception.Message)
        }finally{if($cacheReader){$cacheReader.Dispose()}}
        foreach($cacheEvent in $cacheEvents){$lines.Add($cacheEvent)}
    }
    Complete-RunPhase 'gates'
}

# --- playable build (on the mirror), then copy back
$buildPath=$null
if($Build -and $compileFailed){
    $lines.Add('SKIP build: Editor compilation failed')
}elseif($Build){
    $ciBuildDir=Join-Path $ci ('Builds\Playable\' + $stamp)
    Assert-NoRunnerLink $ciBuildDir
    $exeName = if ($PlayableOutput) { [IO.Path]::GetFileName($PlayableOutput) } else { 'EmberdelveNet.exe' }
    $ciExe=Join-Path $ciBuildDir $exeName
    $buildLog=Join-Path $outDir 'build.log'
    Write-Output 'BUILD playable'
    $buildArgs=@('-batchmode','-nographics','-quit','-projectPath',('"' + $ci + '"'),'-logFile',('"' + $buildLog + '"'),'-executeMethod','Emberdelve.EditorTools.EmberdelveWindowsBuild.BuildNetPlayable','--ember-build-output',('"' + $ciExe + '"'))
    if ($Release) { $buildArgs += '--ember-build-release' }
    if ($RaidSample) { $buildArgs += '--ember-build-raid-sample' }
    if ($MeasureReleaseBuild) { $buildArgs += '--ember-measure-release-build' }
    $buildArgs += @(Get-VerificationAudioArguments)
    $b=Invoke-Unity $buildArgs $TimeoutSeconds
    if($b.ExitCode -eq 0 -and !$b.TimedOut -and (Test-Path -LiteralPath $ciExe)){
        $mainBuildDir = if ($PlayableOutput) { $destination } else { Join-Path $main ('Builds\Playable\' + $stamp) }
        # Different build mirrors can finish together and target the same custom folder.
        # Serialize just publication. Network jobs never take this lock.
        $publishLease = Enter-MirrorRun 'Local\DakaDaka-CI-Playable-Copy' $MirrorWaitSeconds
        try {
            Assert-NoRunnerLink $mainBuildDir
            New-Item -ItemType Directory -Path $mainBuildDir -Force | Out-Null
            & robocopy $ciBuildDir $mainBuildDir /E /NFL /NDL /NJH /NJS /NP | Out-Null
            if($LASTEXITCODE -lt 8){
                $buildPath=Join-Path $mainBuildDir $exeName
                $lines.Add('PASS Build ' + $buildPath)
            }else{$lines.Add('FAIL Build copy-back robocopy exit ' + $LASTEXITCODE); $allPassed=$false}
        } finally { Exit-MirrorRun $publishLease }
    }else{
        $lines.Add('FAIL Build exit=' + $b.ExitCode + ' timedOut=' + $b.TimedOut + ' (see ' + $buildLog + ')')
        $allPassed=$false
    }
    Complete-RunPhase 'build'
}

# --- results
$lines.Add('PHASES seconds ' + (($phaseSeconds.GetEnumerator() | ForEach-Object { $_.Key + '=' + $_.Value }) -join ' '))
$elapsed=[Math]::Round($sw.Elapsed.TotalSeconds,1)
$final='FAIL'; if($allPassed){$final='PASS'}
$lines.Add('RESULT ' + $final + ' set=' + $Set + ' elapsed=' + $elapsed + 's')
$summaryTxt=Join-Path $outDir 'summary.txt'
[IO.File]::WriteAllText($summaryTxt,(($lines -join [Environment]::NewLine) + [Environment]::NewLine),(New-Object System.Text.UTF8Encoding($false)))
$run=[pscustomobject]@{passed=$allPassed;set=$Set;stamp=$stamp;mirror=$ci;editmode=$editSummary;gates=$gatesSummary;build=$buildPath;release=[bool]$Release;raidSample=[bool]$RaidSample;buildCache=(!$NoBuildCache);cacheEvents=$cacheEvents;selectionPlan=$SelectionPlan;skipGates=[bool]$SkipGates;enableAudio=[bool]$EnableAudio;phaseSeconds=$phaseSeconds;elapsedSeconds=$elapsed;summary=$summaryTxt}
[IO.File]::WriteAllText((Join-Path $outDir 'run.json'),($run | ConvertTo-Json -Depth 6),(New-Object System.Text.UTF8Encoding($false)))
Get-Content -LiteralPath $summaryTxt | ForEach-Object {Write-Output $_}
Write-Output ('Evidence: ' + $outDir)
if($allPassed){exit 0}else{exit 1}
} finally {
    if ($null -eq $previousRaidAi) { Remove-Item Env:EMBER_RAID_AI -ErrorAction SilentlyContinue }
    else { $env:EMBER_RAID_AI = $previousRaidAi }
    if ($null -eq $previousLootSearch) { Remove-Item Env:EMBER_LOOT_SEARCH -ErrorAction SilentlyContinue }
    else { $env:EMBER_LOOT_SEARCH = $previousLootSearch }
    Remove-MirrorOwner $leaseName
    Exit-MirrorRun $lease
}
