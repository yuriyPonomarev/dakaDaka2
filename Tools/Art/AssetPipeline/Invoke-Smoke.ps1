[CmdletBinding()]
param(
    [string]$OutputPath,
    [switch]$Video,
    [ValidateSet('CUDA','OPTIX')][string]$Gpu
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
if (-not $OutputPath) { $OutputPath = Join-Path $root 'Logs/ai-pipeline/smoke' }
$output = [IO.Path]::GetFullPath($OutputPath)
$blender = & (Join-Path $PSScriptRoot 'Find-Blender.ps1')

function Invoke-PipelineScript([string]$Name, [string[]]$Arguments) {
    & $blender -b --factory-startup --python-exit-code 9 --python (Join-Path $PSScriptRoot $Name) -- @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Name failed. Blender exit code $LASTEXITCODE." }
}

Invoke-PipelineScript 'create_fixture.py' @($output)
$model = Join-Path $output 'FixtureSword.blend'
Invoke-PipelineScript 'validate_asset.py' @($model, (Join-Path $output 'fixture.json'), '--max-triangles','500','--closed','--fixture')
$renderArgs = @($model, (Join-Path $output 'views'))
if ($Video) { $renderArgs += '--video' }
if ($Gpu) { $renderArgs += @('--gpu', $Gpu) }
Invoke-PipelineScript 'render_asset.py' $renderArgs
