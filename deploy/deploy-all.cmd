@echo off
rem Deploy backend (SMT) then front end (smt-ui). See deploy\deploy-all.ps1 for options.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0deploy-all.ps1" %*
