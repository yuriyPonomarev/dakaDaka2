@echo off
rem ECS client. Each peer receives a server identity. Use separate log labels for two processes.
rem Usage: Start-Client.bat [server IPv4] [log label] [class: warrior or archer] [path of EmberdelveNet.exe]
setlocal
set "EXE=%~dp0..\..\Builds\EmberdelveNet\EmberdelveNet.exe"
set "ADDRESS=127.0.0.1"
set "PORT=7777"
set "SLOT=player1"
set "CLASS=warrior"
if not "%~1"=="" set "ADDRESS=%~1"
if not "%~2"=="" set "SLOT=%~2"
if not "%~3"=="" set "CLASS=%~3"
if not "%~4"=="" set "EXE=%~4"
if not exist "%EXE%" (
    echo Missing ECS player. Run Build-NetPlayable.bat or provide the path to EmberdelveNet.exe.
    exit /b 2
)
start "" /wait "%EXE%" -screen-width 1280 -screen-height 720 -logFile "%~dp0client_%SLOT%.log" -ember-ecs-client %ADDRESS%:%PORT% -ember-class %CLASS%
echo Client exited with code %ERRORLEVEL% ^(log: %~dp0client_%SLOT%.log^)
endlocal
