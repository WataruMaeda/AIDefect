@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0"
set "BRANCH=feature/hinamori-training"
echo AIDefect 更新・起動
tasklist /FI "IMAGENAME eq AIDefect.Manager.exe" /NH | find /I "AIDefect.Manager.exe" >nul
if not errorlevel 1 (
 echo AIDefectを終了してから再実行してください。
 goto :fail
)
set "CURRENT_BRANCH="
for /f "delims=" %%B in ('git branch --show-current') do set "CURRENT_BRANCH=%%B"
echo Windows側の現在のブランチ: %CURRENT_BRANCH%
if not "%CURRENT_BRANCH%"=="%BRANCH%" goto :branchfail
wsl.exe -d Ubuntu-24.04 --cd ~ --exec bash -c "cd AIDefect && test $(git branch --show-current) = feature/hinamori-training && flock -n .hinamori-probe.training.lock git pull --ff-only" || goto :fail
echo Windows側を更新しています...
git pull --ff-only || goto :fail
echo GUIをビルドしています...
dotnet build "Manager\AIDefect.Manager.csproj" -c Release || goto :fail
echo AIDefectを起動します...
start "" "%~dp0Manager\bin\Release\net9.0-windows\AIDefect.Manager.exe"
if errorlevel 1 goto :fail
exit /b 0
:branchfail
echo Windows側のブランチが %BRANCH% ではありません。
:fail
echo 更新または起動に失敗しました。上のログを確認してください。
pause
exit /b 1
