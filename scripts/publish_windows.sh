#!/usr/bin/env bash
# Windows publish must run on native Windows.
echo "ERROR: Windows publish requires a Windows machine."
echo "Use: pwsh scripts/publish_windows.ps1"
exit 1
