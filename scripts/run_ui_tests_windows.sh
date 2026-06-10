#!/usr/bin/env bash
# Windows UI tests must run on native Windows.
echo "ERROR: Windows UI tests require a Windows machine."
echo "Use: pwsh scripts/run_ui_tests_windows.ps1"
echo ""
echo "If you want to run all platform tests from CI, see .github/workflows/ci.yml."
exit 1
