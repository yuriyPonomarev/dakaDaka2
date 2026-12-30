[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ProjectPath,
    [ValidatePattern('\A[A-Za-z_][A-Za-z0-9_.]*(;[A-Za-z_][A-Za-z0-9_.]*)*\z')]
    [string]$TestFilter='Emberdelve.Rules.Tests',
    [string]$UnityExe='C:\Program Files\Unity\Hub\Editor\6000.2.5f1\Editor\Unity.exe',
    [string]$OutputDirectory,
    [ValidateRange(1,100000)][int]$MinimumTests=1,
    # The whole suite (2018 tests, 15 Dec 2026) runs 13 minutes on DakaDaka_ci and longer on the D: mirrors; 900 s cut it off.
    [ValidateRange(30,3600)][int]$TimeoutSeconds=2400,
    [switch]$EnableAudio
)
$ErrorActionPreference='Stop'
# A killed or exiting Editor (or a file sync) can still hold its log for a moment: read shared, and retry.
function Read-SharedText([string]$path){
    for($try=0;;$try++){
        try{
            $stream=[IO.File]::Open($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
            try{return (New-Object IO.StreamReader($stream)).ReadToEnd()}finally{$stream.Dispose()}
        }catch [IO.IOException]{
            if($try -ge 20){return '(could not read '+$path+': '+$_.Exception.Message+')'}
            Start-Sleep -Milliseconds 500
        }
    }
}
. (Join-Path $PSScriptRoot 'MirrorGuard.ps1')
. (Join-Path $PSScriptRoot 'VerificationAudio.ps1')
$project = Resolve-TestMirror $ProjectPath
$lease = Enter-MirrorRun (Get-MirrorMutexName $project)
$previousRaidAi = $env:EMBER_RAID_AI
$env:EMBER_RAID_AI = 'on'
Write-Output 'Verification AI override: on (normal raid population)'
$previousLootSearch = $env:EMBER_LOOT_SEARCH
$env:EMBER_LOOT_SEARCH = 'off'
Write-Output 'Verification loot search: off (containers open fully at once; the search has its own tests)'
try {
Assert-MirrorIdle $project
if(!(Test-Path -LiteralPath $UnityExe -PathType Leaf)){throw 'Unity executable missing'}
if(!(Test-Path -LiteralPath (Join-Path $project 'Assets') -PathType Container)){throw 'Not a Unity project'}
if(!$OutputDirectory){$OutputDirectory=Join-Path $project ('Logs/editmode-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))}
$output = Resolve-VerificationOutput $OutputDirectory $project
New-Item -ItemType Directory -Path $output -Force | Out-Null
$xmlPath=Join-Path $output 'results.xml'
$logPath=Join-Path $output 'editor.log'
$summaryPath=Join-Path $output 'summary.json'
foreach($path in @($xmlPath,$logPath,$summaryPath)){if(Test-Path -LiteralPath $path){throw "Refusing to overwrite evidence: $path"}}
# Test Framework owns Editor exit after its run. -quit can terminate it before tests finish.
$arguments=@('-batchmode','-nographics','-projectPath',('"'+$project+'"'),'-runTests','-testPlatform','EditMode','-testFilter',$TestFilter,'-testResults',('"'+$xmlPath+'"'),'-logFile',('"'+$logPath+'"'))
$arguments += @(Get-VerificationAudioArguments -EnableAudio:$EnableAudio)
$started=[DateTime]::UtcNow
$ownedProcess=Start-Process -FilePath $UnityExe -ArgumentList $arguments -PassThru -WindowStyle Hidden
Write-Output ('START EditMode '+$TestFilter+' pid='+$ownedProcess.Id)
$timedOut=$false
while(!$ownedProcess.WaitForExit(1000)){
    if(([DateTime]::UtcNow-$started).TotalSeconds -gt $TimeoutSeconds){
        $timedOut=$true
        Stop-Process -Id $ownedProcess.Id -Force -ErrorAction SilentlyContinue
        $ownedProcess.WaitForExit()
        break
    }
}
$ownedProcess.Refresh()
$exitCode=$ownedProcess.ExitCode
$problems=[Collections.Generic.List[string]]::new()
$nunitSeconds=$null
$tests=0; $failed=0; $skipped=0; $inconclusive=0; $status='MissingResults'
if(Test-Path -LiteralPath $xmlPath){
    try{
        [xml]$xml=Read-SharedText $xmlPath
        $run=$xml.'test-run'
        if($null -eq $run){throw 'NUnit test-run element missing'}
        $tests=[int]$run.total; $failed=[int]$run.failed
        $skipped=[int]$run.skipped; $inconclusive=[int]$run.inconclusive; $status=[string]$run.result
        # Unity writes the root duration using the machine's decimal separator.
        if ($run.duration) {
            $nunitSeconds=[Math]::Round([double]::Parse($run.duration.Replace(',','.'),[Globalization.CultureInfo]::InvariantCulture),2)
        }
        # A partial match is a successful NUnit run even when another requested fixture was misspelled.
        if ($TestFilter.Contains(';')) {
            $names = @($run.SelectNodes('.//test-case') | ForEach-Object { $_.fullname })
            foreach ($filter in $TestFilter.Split(';')) {
                if (!($names -cmatch ('(^|\.)' + [regex]::Escape($filter) + '([.(]|$)'))) {
                    $problems.Add('No NUnit case matched filter: ' + $filter)
                }
            }
        }
    }catch{$problems.Add('Invalid result XML: '+$_.Exception.Message)}
}else{$problems.Add('No NUnit result XML was produced')}
$log=if(Test-Path -LiteralPath $logPath){Read-SharedText $logPath}else{''}
[regex]::Matches($log,'(?m)^.*(?:error CS\d+|[A-Za-z]+Exception:|Aborting batchmode due to failure)[^\r\n]*') |
    ForEach-Object {$_.Value.Trim()} | Select-Object -Unique | ForEach-Object {$problems.Add($_)}
if($timedOut){$problems.Add('Timed out after '+$TimeoutSeconds+' s; the Editor was stopped')}
$passed=(!$timedOut -and $exitCode -eq 0 -and $status -eq 'Passed' -and $tests -ge $MinimumTests -and $failed -eq 0 -and $skipped -eq 0 -and $inconclusive -eq 0 -and $problems.Count -eq 0)
$compileFailed=(!$tests -and $log -match 'error CS\d+:')
$result=[pscustomobject]@{project=$project;filter=$TestFilter;nunitSeconds=$nunitSeconds;compileFailed=$compileFailed;passed=$passed;exitCode=$exitCode;timedOut=$timedOut;tests=$tests;failed=$failed;skipped=$skipped;inconclusive=$inconclusive;status=$status;enableAudio=[bool]$EnableAudio;problems=@($problems.ToArray());results=$xmlPath;log=$logPath;elapsedSeconds=[Math]::Round(([DateTime]::UtcNow-$started).TotalSeconds,2)}
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $summaryPath -Encoding utf8
Write-Output ((@('FAIL','PASS')[[int]$passed])+' EditMode tests='+$tests+' failures='+$failed+' exit='+$exitCode)
$problems | ForEach-Object {Write-Output $_}
Write-Output ('Evidence: '+$summaryPath)
if($passed){exit 0}else{exit 1}
} finally {
    if ($null -eq $previousRaidAi) { Remove-Item Env:EMBER_RAID_AI -ErrorAction SilentlyContinue }
    else { $env:EMBER_RAID_AI = $previousRaidAi }
    if ($null -eq $previousLootSearch) { Remove-Item Env:EMBER_LOOT_SEARCH -ErrorAction SilentlyContinue }
    else { $env:EMBER_LOOT_SEARCH = $previousLootSearch }
    Exit-MirrorRun $lease
}
