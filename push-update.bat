@echo off
chcp 65001 >nul
cd /d "%~dp0"
git add manifest.json resourcepacks/
git commit -m "Update modpack manifest"
git push origin main
echo.
echo [완료] GitHub에 최신 모드 목록이 업로드되었습니다!
echo 친구들이 마크동아리.exe를 실행하면 자동으로 새 모드가 적용됩니다.
pause
