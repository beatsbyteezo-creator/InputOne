@echo off
setlocal
pushd "%~dp0" || exit /b 1
if exist "bin\AutoStart\InputOne.exe" (
    start "" "bin\AutoStart\InputOne.exe"
    popd
    exit /b 0
)
dotnet run --project InputOne.csproj
set "INPUTONE_EXIT=%ERRORLEVEL%"
popd
if not "%INPUTONE_EXIT%"=="0" pause
exit /b %INPUTONE_EXIT%
