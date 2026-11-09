@echo off
set "APP=%~dp0dist\NotionPomodoro.exe"
if not exist "%APP%" (
  echo NotionPomodoro.exe is missing. Build the project first using the README instructions.
  exit /b 1
)
start "Notion Pomodoro" "%APP%"
