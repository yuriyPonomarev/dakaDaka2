[CmdletBinding()]
param([string]$ReportPath, [switch]$VerifyMeshyBalance)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path

function Get-ToolVersion([string]$Path) {
    if (-not $Path) { return [ordered]@{ path = $null; version = $null } }
    $line = & $Path --version 2>$null | Select-Object -First 1
    [ordered]@{ path = $Path; version = [string]$line }
}

$versions = [ordered]@{}
foreach ($name in 'git','python','node','npm','uv','uvx','winget','meshy','unity','dcc-mcp-cli') {
    $command = Get-Command $name -ErrorAction SilentlyContinue | Select-Object -First 1
    $versions[$name] = Get-ToolVersion $command.Source
}
$toolRoot = Join-Path $env:USERPROFILE 'AI-Tools'
$blockbench = (Get-Command blockbench.exe -ErrorAction SilentlyContinue | Select-Object -First 1).Source
if (-not $blockbench) {
    $candidate = Join-Path $toolRoot 'Blockbench/5.2.2-win64/Blockbench.exe'
    if (Test-Path -LiteralPath $candidate -PathType Leaf) { $blockbench = $candidate }
}
$versions['blockbench'] = [ordered]@{
    path = $blockbench
    version = if ($blockbench) { (Get-Item -LiteralPath $blockbench).VersionInfo.ProductVersion }
}
$codex = (Get-Command codex -ErrorAction SilentlyContinue | Select-Object -First 1).Source
if (-not $codex -and $env:CODEX_ELECTRON_RESOURCES_PATH) {
    $candidate = Join-Path $env:CODEX_ELECTRON_RESOURCES_PATH 'codex.exe'
    if (Test-Path -LiteralPath $candidate -PathType Leaf) { $codex = $candidate }
}
$versions['codex'] = Get-ToolVersion $codex

$blenderVersion = $null
$blenderPython = $null
$blenderError = $null
try {
    $blender = & (Join-Path $PSScriptRoot 'Find-Blender.ps1')
    $blenderVersion = Get-ToolVersion $blender
    $probe = 'import bpy,sys; print("bpy-probe", bpy.app.version_string, sys.version.split()[0])'
    $blenderPython = & $blender -b --factory-startup --python-exit-code 9 --python-expr $probe 2>$null |
        Where-Object { $_ -like 'bpy-probe *' } | Select-Object -First 1
    if ($LASTEXITCODE -ne 0 -or -not $blenderPython) { $blenderError = 'Embedded Python probe failed.' }
} catch { $blenderError = $_.Exception.Message }

$servers = @()
$codexMcpError = $null
if ($codex) {
    try {
        $raw = & $codex mcp list --json 2>$null
        if ($LASTEXITCODE -ne 0) { throw 'codex mcp list failed' }
        $servers = @($raw | ConvertFrom-Json | Select-Object name,enabled)
    } catch { $codexMcpError = 'Could not read MCP names and enabled states.' }
}

$meshy = $null
if ($versions['meshy'].path) {
    try {
        $raw = & $versions['meshy'].path auth status --format json --no-update-check 2>$null
        if (-not $raw) { throw 'meshy auth status returned no data' }
        $status = ($raw | ConvertFrom-Json).result
        $meshy = [ordered]@{
            authenticated = $status.authenticated
            verified = $status.verified
            source = $status.source
        }
        if ($VerifyMeshyBalance) {
            $response = & $versions['meshy'].path balance --format json --no-update-check 2>$null | Out-String | ConvertFrom-Json
            $meshy.balanceReachable = $response.ok -eq $true
            $meshy.balanceErrorCode = $response.error.code
        }
    } catch { $meshy = [ordered]@{ error = 'Could not verify CLI authentication status.' } }
}

$skills = @()
foreach ($dir in @((Join-Path $project '.agents/skills'), (Join-Path $env:USERPROFILE '.agents/skills'))) {
    if (Test-Path -LiteralPath $dir -PathType Container) {
        $skills += @(Get-ChildItem -LiteralPath $dir -Directory |
            Where-Object { $_.Name -match 'dakadaka|blender|dcc|unity|meshy' } |
            ForEach-Object { Join-Path $_.FullName 'SKILL.md' } |
            Where-Object { Test-Path -LiteralPath $_ -PathType Leaf })
    }
}

$gpu = $null
if (Get-Command nvidia-smi -ErrorAction SilentlyContinue) {
    $gpu = @(nvidia-smi --query-gpu=name,driver_version,memory.total --format=csv,noheader 2>$null)
}
$listeners = @()
$listenerError = $null
try {
    $listeners = @([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners() |
        Where-Object Port -in 6400,7801,7802,8080,8188,9765,9876 |
        Select-Object @{name='address';expression={$_.Address.ToString()}}, Port)
} catch { $listenerError = 'Could not enumerate local listeners.' }

$report = [ordered]@{
    schema = 1
    project = $project
    windows = [Environment]::OSVersion.VersionString
    architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
    tools = $versions
    blender = $blenderVersion
    blenderPython = $blenderPython
    blenderError = $blenderError
    nvidia = $gpu
    codexMcp = $servers
    codexMcpError = $codexMcpError
    skillFiles = $skills
    meshyCli = $meshy
    knownTcpListeners = $listeners
    listenerError = $listenerError
}
$json = $report | ConvertTo-Json -Depth 6
if ($ReportPath) {
    $destination = [IO.Path]::GetFullPath($ReportPath)
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
    [IO.File]::WriteAllText($destination, $json + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
}
$json
