@echo off
rem Generate markup/style factories only; Visual Studio owns the running application.
echo Install/update the Mxui Visual Studio VSIX and open the mxaml/mxcss editor.
echo Generated changes will request VS Hot Reload automatically; manual apply remains available.
echo To apply edits automatically without F5, use start-hotreload.cmd instead.
call "%~dp0start-hotreload.cmd" --generate-only --vs-auto-apply %*
exit /b %errorlevel%
