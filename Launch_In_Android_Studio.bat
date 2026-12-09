@echo off
title SmartRoute AI - Launching Android Studio
set "STUDIO_EXE=C:\Program Files\Android\Android Studio\bin\studio64.exe"
set "ANDROID_DIR=%~dp0frontend\android"

if exist "%STUDIO_EXE%" (
    start "" "%STUDIO_EXE%" "%ANDROID_DIR%"
    echo Launched Android Studio for %ANDROID_DIR%
) else (
    echo Android Studio not found at "%STUDIO_EXE%".
    explorer "%ANDROID_DIR%"
)
