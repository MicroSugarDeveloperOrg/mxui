@echo off
setlocal
rem Resolve all repository paths relative to this script, not the caller's directory.
pushd "%~dp0.."
if errorlevel 1 goto root_error

where dotnet >nul 2>&1
if errorlevel 1 (
    echo ERROR: dotnet SDK was not found. Install the .NET 10 SDK and try again.
    set "taskExit=1"
    goto finish
)

echo Building the Mxui Hot Reload tool...
dotnet build "Source\Tools\Mxui.HotReload.Watch\Mxui.HotReload.Watch.csproj" -c Debug --nologo
set "taskExit=%errorlevel%"
if not "%taskExit%"=="0" goto finish

echo.
echo Keep this window open while editing mxaml or mxcss files.
echo Default: software mode with dotnet watch launching the sample.
echo VS F5: the installed Mxui VSIX starts generation automatically. The VS script remains optional.
echo Optional GPU mode: start-hotreload.cmd -- --gpu2d
echo.
set "mxuiHotReloadDll="
for /f "delims=" %%I in ('dotnet msbuild "Source\Tools\Mxui.HotReload.Watch\Mxui.HotReload.Watch.csproj" -nologo -property:Configuration=Debug -getProperty:TargetPath') do set "mxuiHotReloadDll=%%I"
if not exist "%mxuiHotReloadDll%" (
    echo ERROR: The built Hot Reload tool was not found at "%mxuiHotReloadDll%".
    set "taskExit=1"
    goto finish
)
dotnet "%mxuiHotReloadDll%" "Source\Samples\HotReload\HotReloadSample.Shared\HotReloadSample.Shared.csproj" --run-project "Source\Samples\HotReload\HotReloadSample.WinForms\HotReloadSample.WinForms.csproj" %*
set "taskExit=%errorlevel%"

:finish
popd
echo.
if not "%taskExit%"=="0" echo Hot Reload exited with code %taskExit%. See the errors above.
pause
exit /b %taskExit%

:root_error
echo ERROR: Could not open the repository directory relative to this script.
pause
exit /b 1
