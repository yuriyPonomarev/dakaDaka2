<#
.SYNOPSIS
Plays one offline raid on a fixed level in a hidden, silent client and records what the review in it shows.
.EXAMPLE
# One flight through all rooms of floor 1 (about 5 minutes of video).
Tools/Showcase/Record-Review.ps1 -Client Builds/Showcase -Out Logs/review/mist-tour -Review tour -Seed 834600021
.EXAMPLE
# Stills of floor 1, x:y:z:yaw:pitch, each with and without the mist.
Tools/Showcase/Record-Review.ps1 -Client Builds/Showcase -Out Logs/review/mist-stills -Review mist -Seed 834600021 -Shots '-6.3:1.75:0.6:12:24'
.NOTES
See Assets/Emberdelve/ECS/App/Review/Showcase/README.md. The seed of a played raid stands in Player.log: "run-started ... seed=N".
#>
param(
    [Parameter(Mandatory)][string]$Client,
    [Parameter(Mandatory)][string]$Out,
    # mist: all three floors with flights, J switch, lamp, barrel and cost. alive: the same with living monsters. tour: one flight, floor 1.
    [ValidateSet('mist','alive','tour')][string]$Review = 'mist',
    [long]$Seed = 834600021,
    [string]$Shots,
    # Stills also show every part of the mist alone: body, sheets, stairs, falls.
    [switch]$Parts,
    # floor:from-to,... in cells of the walk grid
    [string]$Fly,
    [string]$Quality = 'PC High',
    [int]$Minutes = 20
)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path "$PSScriptRoot\..\..").Path
$client = [IO.Path]::GetFullPath([IO.Path]::Combine($project, $Client))
$folder = [IO.Path]::GetFullPath([IO.Path]::Combine($project, $Out))
if (!(Test-Path -LiteralPath "$client\EmberdelveNet.exe")) { throw "No client in $client. Tools/Showcase/Build-Client.ps1 builds one." }
if (Test-Path -LiteralPath $folder) { throw "Recording already exists: $folder" }
New-Item -ItemType Directory -Path $folder | Out-Null
# A seed that was logged as a negative number is the same level.
if ($Seed -lt 0) { $Seed += 4294967296 }
$log = "$folder.log"
$options = @('-batchmode','-force-d3d11','-disableaudio','-screen-fullscreen','0','-screen-width','1920','-screen-height','1080',
    '-screen-quality',"`"$Quality`"",'-logFile',"`"$log`"",'--ember-profile-dir',"`"$folder`"",'-emberdelveRaidSeed',"$Seed",
    '-ember-ecs-raid','-ember-sample-raid','-ember-sample-descent','-ember-sample-video','-ember-sample-smooth','-ember-sample-mist')
if ($Review -ne 'mist') { $options += "-ember-sample-mist-$Review" }
if ($Shots) { $options += @('-ember-sample-mist-shots',$Shots) }
if ($Parts) { $options += '-ember-sample-mist-parts' }
if ($Fly) { $options += @('-ember-sample-mist-fly',$Fly) }
$player = Start-Process "$client\EmberdelveNet.exe" -WorkingDirectory $client -ArgumentList $options -WindowStyle Hidden -PassThru
if (!$player.WaitForExit($Minutes * 60000)) { $player.Kill(); throw "Stopped after $Minutes minutes, see $log" }
Select-String -LiteralPath $log -Pattern '\[RaidSample\] (mist|done)|Exception' | ForEach-Object Line
if (!(Select-String -Quiet -LiteralPath $log -SimpleMatch '[RaidSample] done=0')) { throw "The review failed, see $log" }
"Recorded $folder"
