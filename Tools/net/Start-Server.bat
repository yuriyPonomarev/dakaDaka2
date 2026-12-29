@echo off
rem Dedicated server: headless, listens on 127.0.0.1 only (no firewall prompt). Stop it with Stop-Server.bat or by creating server.quit.
rem Usage: Start-Server.bat [path of EmberdelveNet.exe]
setlocal
set "EXE=%~dp0..\..\Builds\EmberdelveNet\EmberdelveNet.exe"
if not "%~1"=="" set "EXE=%~1"
set "PORT=7777"
set "QUITFILE=%~dp0server.quit"
if exist "%QUITFILE%" del "%QUITFILE%"
if not exist "%EXE%" (
    echo Missing ECS player. Run Build-NetPlayable.bat or provide the path to EmberdelveNet.exe.
    exit /b 2
)
start "" /wait "%EXE%" -batchmode -nographics -logFile "%~dp0server.log" -ember-ecs-server 127.0.0.1:%PORT% -ember-ecs-quit-file "%QUITFILE%"
echo Server exited with code %ERRORLEVEL% ^(log: %~dp0server.log^)
endlocal
