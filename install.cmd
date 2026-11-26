@echo off
rem Exile Strip installer: double-click to install.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
