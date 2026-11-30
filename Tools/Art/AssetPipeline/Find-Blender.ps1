# Returns the selected executable without modifying the user environment.
$override = $env:BLENDER_EXE
if ($override) {
    if (Test-Path -LiteralPath $override -PathType Leaf) {
        return (Resolve-Path -LiteralPath $override).Path
    }
    throw "BLENDER_EXE points to a missing file: $override"
}
$lts = Join-Path $env:ProgramFiles 'Blender Foundation\Blender 5.2\blender.exe'
if (Test-Path -LiteralPath $lts -PathType Leaf) { return $lts }
$onPath = Get-Command blender.exe -CommandType Application -ErrorAction SilentlyContinue
if ($onPath) { return $onPath.Source }
throw 'Blender was not found. Set BLENDER_EXE to an installed blender.exe.'
