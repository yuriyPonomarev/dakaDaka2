@echo off
rem Local ECS host. The first argument is a log label. Connections get their identity on the server.
rem Usage: Start-Host.bat [log label] [class: warrior or archer] [path of EmberdelveNet.exe]
setlocal
set "EXE=%~dp0..\..\Builds\EmberdelveNet\EmberdelveNet.exe"
set "PORT=7777"
set "SLOT=host"
set "CLASS=warrior"
if not "%~1"=="" set "SLOT=%~1"
if not "%~2"=="" set "CLASS=%~2"
if not "%~3"=="" set "EXE=%~3"
if not exist "%EXE%" (
    echo Missing ECS player. Run Build-NetPlayable.bat or provide the path to EmberdelveNet.exe.
    exit /b 2
)
start "" /wait "%EXE%" -screen-width 1280 -screen-height 720 -logFile "%~dp0host_%SLOT%.log" -ember-ecs-host 127.0.0.1:%PORT% -ember-class %CLASS%
echo Host exited with code %ERRORLEVEL% ^(log: %~dp0host_%SLOT%.log^)
endlocal
