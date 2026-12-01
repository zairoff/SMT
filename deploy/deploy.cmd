@echo off
rem Deploy SMT.Api to IIS on this machine. See deploy\iis\deploy.ps1 for options.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0iis\deploy.ps1" %*
