@echo off
setlocal
cd /d "%~dp0"
set "AE_CHECK_ONLY="
if /i "%~1"=="--check" set "AE_CHECK_ONLY=1"
powershell.exe -NoProfile -NonInteractive -Command ^
  "$ErrorActionPreference='Stop'; $path=$env:ASSETEDITOR_EXE;" ^
  "if(!$path -and (Test-Path -LiteralPath '.local\AssetEditor.path')){$path=(Get-Content -Raw -Encoding UTF8 -LiteralPath '.local\AssetEditor.path').Trim()};" ^
  "if(!$path){throw 'Set ASSETEDITOR_EXE to the v0.81 AssetEditor.exe path.'};" ^
  "$exe=Get-Item -LiteralPath $path; if($exe.Name -ine 'AssetEditor.exe' -or $exe.VersionInfo.ProductVersion -ne '0.81.0+55ccbcb58f4a58337b276973e9e2cffe086cc429'){throw 'Expected the official AssetEditor v0.81 executable.'};" ^
  "$plugin=Join-Path $PWD 'DevPlugins\git-manager'; $meta=Get-Content -Raw -LiteralPath (Join-Path $plugin 'plugin.json') | ConvertFrom-Json;" ^
  "if($meta.id -cne 'git-manager' -or $meta.assetEditorVersion -ne '0.81.0' -or $meta.entryAssembly -cne 'Editors.GitManager.dll' -or !(Test-Path -LiteralPath (Join-Path $plugin $meta.entryAssembly))){throw 'Build the Git Manager test plugin first.'};" ^
  "$pending=Join-Path $HOME 'AssetEditor\PluginChanges\Pending'; if((Test-Path -LiteralPath $pending) -and (Get-ChildItem -Force -LiteralPath $pending)){throw 'Resolve pending plugin changes in AE before testing.'};" ^
  "if($env:AE_CHECK_ONLY){Write-Output ('Checked ' + $exe.FullName + ' and ' + $plugin); exit 0};" ^
  "if(Get-Process -Name AssetEditor -ErrorAction SilentlyContinue){throw 'Save your work and close AssetEditor before running this test.'};" ^
  "$start=[Diagnostics.ProcessStartInfo]::new($exe.FullName); $start.WorkingDirectory=$exe.DirectoryName; $start.UseShellExecute=$false;" ^
  "$start.EnvironmentVariables['ASSETEDITOR_PLUGIN_PATHS']=$plugin; [void][Diagnostics.Process]::Start($start)"
if errorlevel 1 (
    if not defined AE_CHECK_ONLY pause
    exit /b 1
)
exit /b 0
