[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)][string]$Script,
    [Parameter(ValueFromRemainingArguments)][string[]]$ScriptArgs
)
$ErrorActionPreference = 'Stop'
$blender = & (Join-Path $PSScriptRoot 'Find-Blender.ps1')
$scriptPath = (Resolve-Path -LiteralPath $Script).Path
& $blender -b --factory-startup --python-exit-code 9 --python $scriptPath -- @ScriptArgs
if ($LASTEXITCODE -ne 0) { throw "Blender exited with code $LASTEXITCODE" }
