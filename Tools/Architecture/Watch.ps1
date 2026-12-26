# Windows user session only. No administrator privileges or system service.
[CmdletBinding()]
param([switch]$Remove, [switch]$SessionOnly)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
if ($root -ne 'C:\Users\yrapa\OneDrive\Desktop\Unity_DakaDaka\DakaDaka_clean_handoff' -or
    (Get-Location).Path -ne $root -or (git rev-parse --show-toplevel) -ne $root.Replace('\','/')) {
    throw 'Run this script from the development checkout.'
}
$scriptFile = Join-Path $PSScriptRoot 'update.py'
$python = (Get-Command pythonw.exe).Source
$arguments = '-B "' + $scriptFile + '" --watch'
$path = Join-Path ([Environment]::GetFolderPath('Startup')) 'DakaDaka Architecture.lnk'
if (-not $SessionOnly) {
    $shell = New-Object -ComObject WScript.Shell
    $link = $shell.CreateShortcut($path)
    if ((Test-Path -LiteralPath $path) -and $link.Arguments -ne $arguments) {
        throw 'A different shortcut uses this name.'
    }
    if ($Remove) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    } else {
        $link.TargetPath = $python
        $link.Arguments = $arguments
        $link.WorkingDirectory = $root
        $link.Description = 'Refresh the local DakaDaka architecture board'
        $link.Save()
        Write-Output $path
    }
}
if ($Remove) {
    & python -B $scriptFile --stop
} else {
    Start-Process -FilePath $python -ArgumentList $arguments -WorkingDirectory $root -WindowStyle Hidden -PassThru |
        Select-Object Id,ProcessName
}
