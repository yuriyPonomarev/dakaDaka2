<#
.SYNOPSIS
Builds the Development client the recordings need, hidden and silent, over the previous one. When only code has changed since the last
full build, it puts just the new code into the client, which is much faster.
.EXAMPLE
Tools/Showcase/Build-Client.ps1 -Output Builds/Showcase
.EXAMPLE
# Build everything, whatever has changed.
Tools/Showcase/Build-Client.ps1 -Output Builds/Showcase -Full
.NOTES
See Assets/Emberdelve/ECS/App/Review/Showcase/README.md. Close a client that runs from the same folder first.
#>
param(
    [Parameter(Mandatory)][string]$Output,
    [switch]$Full,
    # Leaves the processor to other programs, such as a client somebody is playing in.
    [switch]$Background,
    [string]$Unity = $(if ($env:UNITY_EDITOR) { $env:UNITY_EDITOR } else { 'C:\Unity\6000.2.5f1\Editor\Unity.exe' })
)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path "$PSScriptRoot\..\..").Path
$folder = [IO.Path]::GetFullPath([IO.Path]::Combine($project, $Output))
$inputs = "$folder\showcase-inputs.txt"
if (!(Test-Path -LiteralPath $Unity)) { throw "No Unity editor at $Unity. Set -Unity or UNITY_EDITOR." }
if (Get-Process EmberdelveNet -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$folder\*" }) { throw "A client still runs from $folder" }

# Everything the client is made of. Unity rewrites its settings without changing them, so those count by content.
function Get-Inputs {
    $found = @{}
    foreach ($file in [IO.DirectoryInfo]::new("$project\Assets").EnumerateFiles('*', 'AllDirectories')) {
        $found[$file.FullName.Substring($project.Length + 1)] = "$($file.Length) $($file.LastWriteTimeUtc.Ticks)"
    }
    foreach ($file in @([IO.DirectoryInfo]::new("$project\ProjectSettings").EnumerateFiles('*', 'AllDirectories')) +
            @([IO.DirectoryInfo]::new("$project\Assets\Settings").EnumerateFiles('*', 'AllDirectories')) + @([IO.DirectoryInfo]::new("$project\Packages").EnumerateFiles('*', 'AllDirectories'))) {
        $found[$file.FullName.Substring($project.Length + 1)] = (Get-FileHash -LiteralPath $file.FullName).Hash
    }
    $found
}

# Why the code alone is not enough, or nothing.
function Get-FullReason($now) {
    if ($Full) { return 'asked for' }
    if (!(Test-Path -LiteralPath "$folder\EmberdelveNet.exe") -or !(Test-Path -LiteralPath $inputs)) { return 'no earlier full build is known' }
    $then = @{}
    foreach ($line in [IO.File]::ReadAllLines($inputs)) { $name, $state = $line.Split('|'); $then[$name] = $state }
    $changed = @($now.Keys | Where-Object { $then[$_] -ne $now[$_] }) + @($then.Keys | Where-Object { !$now.ContainsKey($_) })
    foreach ($name in $changed) {
        # Documents and the tests are not in the client, and nothing in it uses code of the editor.
        if ($name -match '\.md(\.meta)?$' -or $name -match '\\(Editor|Tests)(\\|\.meta$)') { continue }
        # The performance test package writes the time of every build into these.
        if ($name -match '^Assets\\Resources(\.meta|\\PerformanceTestRun\w*\.json(\.meta)?)$') { continue }
        # Data of other assemblies is baked into scenes and has to match the code.
        if ($name -notmatch '^Assets\\Emberdelve\\ECS\\(View|UI|App)\\.*(\.cs|\.cs\.meta|\\[^.\\]+\.meta)$') { return "$name has changed" }
        if ($name -notmatch '\.cs$' -or !(Test-Path -LiteralPath "$project\$name.meta")) { continue }
        # Assets store values by the layout of their class. Base classes and plain serialized ones do not appear there by themselves.
        if (Select-String -Quiet -LiteralPath "$project\$name" -Pattern '\[(System\.)?Serializable|\babstract class\b|^    (public |internal )?enum\b') {
            return "$name has a type that may be stored in assets"
        }
        $stem = (Split-Path $name -Leaf).Split('.')[0]
        foreach ($meta in Get-ChildItem -Path "$project\$(Split-Path $name)\*" -Include "$stem.cs.meta", "$stem.*.cs.meta") {
            $guid = (Select-String -LiteralPath $meta.FullName -Pattern '^guid: (\w+)').Matches[0].Groups[1].Value
            $user = git -C $project grep --untracked -l $guid -- '*.prefab' '*.unity' '*.asset' | Select-Object -First 1
            if ($user) { return "$name has values stored in $user" }
        }
    }
}

$clock = [Diagnostics.Stopwatch]::StartNew()
$now = Get-Inputs
$reason = Get-FullReason $now
$method = if ($reason) { 'EmberdelveWindowsBuild.BuildNetPlayable' } else { 'ShowcaseBuild.BuildScripts' }
if ($reason) { "Full build: $reason" } else { 'Only the code has changed' }
$log = "$project\Logs\showcase-build.log"
# A full build that stops half way leaves no client to put code into.
if ($reason -and (Test-Path -LiteralPath $inputs)) { Remove-Item -LiteralPath $inputs }
$env:EMBER_BUILD_CACHE = '0'
$build = Start-Process $Unity -PassThru -WindowStyle Hidden -ArgumentList @('-batchmode','-nographics','-quit','-disableaudio','-timestamps',
    '-projectPath',"`"$project`"",'-logFile',"`"$log`"",'-executeMethod',"Emberdelve.EditorTools.$method",
    '--ember-build-output',"`"$folder\EmberdelveNet.exe`"")
if ($Background) { $build.PriorityClass = 'BelowNormal' }
$build.WaitForExit()
if ($build.ExitCode) {
    Select-String -LiteralPath $log -Pattern 'error CS|Shader error|Burst error' | Select-Object -First 10 | ForEach-Object Line
    throw "Build failed ($($build.ExitCode)), see $log"
}
# What the last full build was made of. Files that changed while it ran count as changed.
if ($reason) { [IO.File]::WriteAllLines($inputs, [string[]]@($now.Keys | Sort-Object | ForEach-Object { "$_|$($now[$_])" })) }
# The client may not wait for a remote profiler: Windows would ask about the firewall.
$boot = "$folder\EmberdelveNet_Data\boot.config"
$kept = @([IO.File]::ReadAllLines($boot) | Where-Object { $_ -notmatch '^player-connection' }) +
    'player-connection-listen-address=127.0.0.1' + 'player-connection-multicast=false'
[IO.File]::WriteAllLines($boot, [string[]]$kept)
"Built $folder in $([int]$clock.Elapsed.TotalSeconds) s"
