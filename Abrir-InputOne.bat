@echo off
setlocal
pushd "%~dp0" || exit /b 1
if exist "%ProgramFiles%\InputOne\InputOne.exe" (
    start "" "%ProgramFiles%\InputOne\InputOne.exe" --show
    popd
    exit /b 0
)
dotnet run --project InputOne.csproj -- --show
set "INPUTONE_EXIT=%ERRORLEVEL%"
popd
if not "%INPUTONE_EXIT%"=="0" pause
exit /b %INPUTONE_EXIT%
