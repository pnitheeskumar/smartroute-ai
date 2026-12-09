@echo off
echo ========================================
echo Starting SmartRoute AI...
echo ========================================
start cmd /k "cd /d %~dp0backend\SmartRouteAI.Api && dotnet run --no-launch-profile --urls http://localhost:5000"
timeout /t 4 /nobreak > nul
start cmd /k "cd /d %~dp0frontend && npm run dev"
echo.
echo Both services have been launched in separate windows:
echo   - Backend API : http://localhost:5000 (SQLite local database)
echo   - Frontend App: http://localhost:5173
echo.
pause
