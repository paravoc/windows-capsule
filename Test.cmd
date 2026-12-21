@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "APP=DynamicIsland.exe"
if not exist "%APP%" (
    set "APP=artifacts\windows\win-x64\DynamicIsland.exe"
    if /i "%PROCESSOR_ARCHITECTURE%"=="ARM64" set "APP=artifacts\windows\win-arm64\DynamicIsland.exe"
)
if not exist "%APP%" (
    echo No local build found. Extract the test package or build the application first.
    goto failed
)
set "OUT=artifacts\checks\run-%RANDOM%-%RANDOM%"
if exist "%OUT%" goto failed
mkdir "%OUT%" || goto failed
echo Running desktop checks. Keep this window open.
for %%T in (verify verify-drag verify-notes) do (
    echo Checking %%T...
    start "" /wait "%APP%" --%%T "%OUT%\%%T"
    if errorlevel 1 goto failed
    if not exist "%OUT%\%%T\--%%T.txt" goto failed
    findstr /b /c:"OK " "%OUT%\%%T\--%%T.txt" >nul || goto failed
)
echo All three suites passed. Reports in "%OUT%".
popd
if /i not "%~1"=="--no-pause" pause
exit /b 0

:failed
echo Checks failed. Verify that .NET Desktop Runtime 10 is installed for your CPU.
if defined OUT echo Reports in "%OUT%".
popd
if /i not "%~1"=="--no-pause" pause
exit /b 1
