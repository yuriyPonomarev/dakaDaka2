# Compare two processes in the same live raid. A loopback-only lease, firewall
# rules and the build identity have already been checked by Run-RaidComparison.
function Invoke-RaidProcessPair([string]$PlayerPath, [string]$OutputPath) {
    $udp = [Net.Sockets.UdpClient]::new([Net.IPEndPoint]::new([Net.IPAddress]::Loopback, 0))
    try { $endpoint = '127.0.0.1:' + $udp.Client.LocalEndPoint.Port }
    finally { $udp.Dispose() }
    $children = @{}
    $roles = @('server','client')
    $engines = @()
    $rows = [Collections.Generic.List[object]]::new()
    function Wait-RaidPairFlag([string]$Flag, [string[]]$Names, [int]$Seconds) {
        $limit = [DateTime]::UtcNow.AddSeconds($Seconds)
        while ($true) {
            foreach ($child in $children.Values) {
                if ($child.HasExited) { throw "Player exited before $Flag, see $OutputPath" }
            }
            if (!($Names | Where-Object { !(Test-Path -LiteralPath "$OutputPath/$_/$Flag") })) { return }
            if ([DateTime]::UtcNow -gt $limit) { throw "Timed out waiting for $Flag, see $OutputPath" }
            Start-Sleep -Milliseconds 100
        }
    }
    try {
        foreach ($role in $roles) {
            $profile = Join-Path $OutputPath $role
            New-Item -ItemType Directory -Path $profile -ErrorAction Stop | Out-Null
            $options = @('-batchmode', (Get-VerificationAudioArguments), '-ember-sample-pair',
                "-ember-ecs-$role", $endpoint, '--ember-profile-dir', ('"'+$profile+'"'),
                '-logFile', ('"'+$OutputPath+'\'+$role+'.log"'))
            if ($role -eq 'server') { $options += '-nographics' }
            else { $options += @('-force-d3d11','-force-gfx-mt','-screen-fullscreen','0','-screen-width','1920','-screen-height','1080') }
            $children[$role] = Start-Process -FilePath $PlayerPath -WorkingDirectory (Split-Path -Parent $PlayerPath) -ArgumentList $options -WindowStyle Hidden -PassThru
            if ($role -eq 'server') { Wait-RaidPairFlag 'bound' @('server') 45 }
        }
        Wait-RaidPairFlag 'ready' $roles 55
        $tick = Get-Content -Raw -LiteralPath "$OutputPath/server/ready"
        if ($tick -notmatch '^\d+$' -or $tick -ne (Get-Content -Raw -LiteralPath "$OutputPath/client/ready")) {
            throw 'Mismatched first floor clocks'
        }
        # The Windows per-process 3D engines provide interval load only. Keep
        # their values separate from the frame durations reported by Unity.
        try {
            $category = [Diagnostics.PerformanceCounterCategory]::new('GPU Engine')
            $pattern = 'pid_' + $children.client.Id + '_*engtype_3D'
            foreach ($instance in $category.GetInstanceNames()) {
                if ($instance -notlike $pattern) { continue }
                $counter = [Diagnostics.PerformanceCounter]::new('GPU Engine','Utilization Percentage',$instance,$true)
                $engines += $counter
                $null = $counter.NextValue()
            }
        } catch { Write-Warning "GPU engine counters unavailable. $($_.Exception.Message)" }
        Start-Sleep -Seconds 4
        foreach ($role in $roles) { [IO.File]::WriteAllText("$OutputPath/$role/start", $tick) }
        $watch = [Diagnostics.Stopwatch]::StartNew()
        for ($i=0; $i -lt 12; ++$i) {
            $wait = [int](1000*$i+500-$watch.ElapsedMilliseconds)
            if ($wait -gt 0) { Start-Sleep -Milliseconds $wait }
            foreach ($role in $roles) {
                $child = $children[$role]
                $child.Refresh()
                if ($child.HasExited) { throw "Early exit of $role, see $OutputPath" }
                $gpu = $null
                if ($role -eq 'client') {
                    foreach ($counter in $engines) {
                        try {
                            $value = $counter.NextValue()
                            if ($null -eq $gpu -or $value -gt $gpu) { $gpu = $value }
                        } catch { Write-Warning 'GPU engine unavailable during sample' }
                    }
                }
                if ($null -ne $gpu) { $gpu = $gpu.ToString('F3',[Globalization.CultureInfo]::InvariantCulture) }
                $rows.Add([pscustomobject]@{role=$role; id=$child.Id; utcTicks=[DateTime]::UtcNow.Ticks;
                    privateBytes=$child.PrivateMemorySize64; workingSetBytes=$child.WorkingSet64; busiest3DPercent=$gpu})
            }
        }
        $rows | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath "$OutputPath/process.csv"
        Wait-RaidPairFlag 'done' $roles 20
        foreach ($role in $roles) { [IO.File]::WriteAllText("$OutputPath/$role/finish",'') }
        foreach ($role in $roles) {
            $child = $children[$role]
            if (!$child.WaitForExit(20000) -or $child.ExitCode -ne 0) { throw "$role exit failed" }
            $log = "$OutputPath/$role.log"
            if (!(Select-String -Quiet -LiteralPath $log -SimpleMatch '[RaidPair] complete') -or
                (Select-String -Quiet -LiteralPath $log -Pattern '^[\w.]+Exception:|Cannot find TypeIndex|Error when processing.*AsyncLoadSceneJob')) {
                throw "Check $role log at $log"
            }
            $memory = @(Import-Csv -LiteralPath "$OutputPath/$role/memory.csv")
            $frames = @(Import-Csv -LiteralPath "$OutputPath/$role/frames.csv")
            if ($memory.Count -ne 13 -or [long]$memory[-1].serverTick -le [long]$memory[0].serverTick -or
                $frames.Count -lt 1 -or $frames.Count -ne [int](Get-Content -Raw -LiteralPath "$OutputPath/$role/done") -or
                ($memory | Where-Object { [long]$_.unityUsedBytes -le 0 -or [long]$_.unityReservedBytes -lt [long]$_.unityUsedBytes })) {
                throw "Missing $role clock, frame or memory data"
            }
            # A stripped Release can have neither GC counter. Accept the sentinel
            # only if the independent startup probes also reported no support.
            $support = Select-String -LiteralPath $log -Pattern '^\[RaidPair\] role=.* main=(True|False) recorder=(True|False)$' | Select-Object -First 1
            if (!$support) { throw "Missing $role counter probes" }
            $main = $support.Matches[0].Groups[1].Value -eq 'True'
            $recorder = $support.Matches[0].Groups[2].Value -eq 'True'
            $mainSamples = $gcSamples = $gpuSamples = 0
            $timestamps = [Collections.Generic.HashSet[UInt64]]::new()
            foreach ($frame in $frames) {
                if ($frame.mainThreadBytes -notmatch '^(-1|[0-9]+)$' -or $frame.gcFrameBytes -notmatch '^(-1|[0-9]+)$' -or
                    $frame.gpuMs -notmatch '^(-1\.0+|[0-9]+\.[0-9]+)$' -or $frame.deviceStart -notmatch '^[0-9]+$') {
                    throw "Malformed $role counter sample"
                }
                if ([long]$frame.mainThreadBytes -ge 0) { ++$mainSamples }
                if ([long]$frame.gcFrameBytes -ge 0) { ++$gcSamples }
                if ([double]$frame.gpuMs -gt 0 -and [uint64]$frame.deviceStart -gt 0 -and $timestamps.Add([uint64]$frame.deviceStart)) {
                    ++$gpuSamples
                }
            }
            if (($main -and $mainSamples -ne $frames.Count) -or (!$main -and $mainSamples) -or
                ($recorder -ne ($gcSamples -gt 0))) { throw "Inconsistent $role allocation counters" }
            Write-Output "$role valid samples: mainAlloc=$mainSamples gcFrame=$gcSamples uniqueGpu=$gpuSamples"
            $first = [long]$memory[0].utcTicks
            $last = [long]$memory[-1].utcTicks
            $matched = @($rows | Where-Object { $_.role -eq $role -and $_.utcTicks -ge $first -and $_.utcTicks -le $last })
            if ($matched.Count -ne 12) { throw "Incomplete process samples for $role" }
            Write-Output "$role OK pid=$($child.Id) frames=$($frames.Count) clock=$tick"
        }
    } finally {
        foreach ($counter in $engines) { $counter.Dispose() }
        foreach ($child in $children.Values) {
            if (!$child.HasExited) { $child.Kill(); $child.WaitForExit() }
            $child.Dispose()
        }
    }
}
