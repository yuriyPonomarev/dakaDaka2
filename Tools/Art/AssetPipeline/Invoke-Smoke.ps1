[CmdletBinding()]
param(
    [string]$OutputPath,
    [switch]$Video,
    [ValidateSet('CUDA','OPTIX')][string]$Gpu
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
if ($OutputPath) {
    $output = $models = [IO.Path]::GetFullPath($OutputPath)
} else {
    $output = Join-Path $root 'Logs/ai-pipeline/smoke'
    $models = Join-Path $root 'Tools/LocalOnly/Fixtures/Smoke'
}
$blender = & (Join-Path $PSScriptRoot 'Find-Blender.ps1')

function Invoke-PipelineScript([string]$Name, [string[]]$Arguments) {
    & $blender -b --factory-startup --python-exit-code 9 --python (Join-Path $PSScriptRoot $Name) -- @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Name failed. Blender exit code $LASTEXITCODE." }
}

Invoke-PipelineScript 'create_fixture.py' @($models)
$model = Join-Path $models 'FixtureSword.blend'
Invoke-PipelineScript 'validate_asset.py' @($model, (Join-Path $output 'fixture.json'), '--max-triangles','500','--closed','--fixture')
$renderArgs = @($model, (Join-Path $output 'views'))
if ($Video) { $renderArgs += '--video' }
if ($Gpu) { $renderArgs += @('--gpu', $Gpu) }
Invoke-PipelineScript 'render_asset.py' $renderArgs
