@echo off
setlocal EnableExtensions DisableDelayedExpansion
pushd "%~dp0" || exit /b 1
if not exist "Panel-3.1.2.cs" goto failed
if not exist "Qstamp-3.1.2.html" goto failed
if exist "Library" goto check
mkdir "Library" || goto dataerror
mkdir "Library\media" || goto dataerror
> "Library\library.json" echo {"version":1,"rev":"00000000-0000-4000-8000-000000000000","groups":[],"items":[]}
if errorlevel 1 goto dataerror
:check
for %%P in (display hotkey keep-window) do if not exist "Qstamp.%%P.txt" if exist "QFace.%%P.txt" copy /b "QFace.%%P.txt" "Qstamp.%%P.txt" >nul
if not exist "Library\library.json" goto dataerror
if exist "QstampPanel-3.1.2.exe" goto go
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%fx%\csc.exe" set "fx=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%fx%\csc.exe" goto missing
"%fx%\csc.exe" /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ /out:QstampPanel-3.1.2.exe /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Runtime.Serialization.dll /r:System.Xml.dll Panel-3.1.2.cs
if errorlevel 1 goto failed
:go
if /i "%~1"=="--sync-self-test" (
 start "" "%CD%\QstampPanel-3.1.2.exe" --sync-self-test
) else if /i "%~1"=="--preview-self-test" (
 start "" "%CD%\QstampPanel-3.1.2.exe" --preview-self-test
) else (
 start "" "%CD%\QstampPanel-3.1.2.exe"
)
popd
exit /b 0
:dataerror
echo Could not find or create Library\library.json. Check permissions and the data folder.
echo Existing library folders will not be overwritten. Please check the guide.
pause
popd
exit /b 1
:missing
echo Please enable .NET Framework 4.8 on Windows or use Qstamp-3.1.2.html alone.
:failed
echo The panel was not built. You can still use Qstamp-3.1.2.html.
pause
popd
exit /b 1
