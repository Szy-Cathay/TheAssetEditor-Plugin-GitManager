#Requires -Version 5.1
param(
    [ValidatePattern('^[A-Za-z0-9-]+$')][string]$Build = (Get-Date -Format 'yyyyMMdd-HHmmss'),
    [switch]$Isolated
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $root
try {
    $pin = '55ccbcb58f4a58337b276973e9e2cffe086cc429'
    if ((git -C TheAssetEditor rev-parse HEAD) -ne $pin) { throw 'Expected AE v0.81.' }
    $changes = git -C TheAssetEditor --no-optional-locks status --porcelain
    if ($LASTEXITCODE -or $changes) { throw 'Check the AssetEditor submodule.' }
    $stage = Join-Path $root ('.local\verify-' + [guid]::NewGuid().ToString('N').Substring(0,8))
    # The running AE process can still hold the previous development DLL open.
    $plugins = if ($Isolated) { Join-Path $stage 'DevPlugins' } else { Join-Path $root 'DevPlugins' }
    dotnet build GitManager.slnx -c Release --nologo -clp:ErrorsOnly "-p:DevPluginsDirectory=$plugins/"
    if ($LASTEXITCODE) { throw 'Build failed.' }
    dotnet test Test.GitManager -c Release --no-build --nologo
    if ($LASTEXITCODE) { throw 'Tests failed.' }
    # Only the offline host needs GameWorld. Serialize its MonoGame content builds
    # so concurrent configurations cannot write the same .xnb files.
    dotnet build Test.GitManager.Host/Test.GitManager.Host.csproj -c Release --nologo -clp:ErrorsOnly -m:1
    if ($LASTEXITCODE) { throw 'Offline host build failed.' }
    $folder = Join-Path $plugins 'git-manager'
    $manifest = Get-Content -Raw -LiteralPath (Join-Path $folder 'plugin.json') | ConvertFrom-Json
    if ($manifest.id -cne 'git-manager' -or $manifest.assetEditorVersion -ne '0.81.0' -or
        $manifest.entryAssembly -cne 'Editors.GitManager.dll' -or $manifest.dependsOn.Count -ne 0) { throw 'Unexpected plugin manifest.' }
    $entry = Join-Path $folder $manifest.entryAssembly
    $built = Join-Path $root "Editors.GitManager\bin\Release\net10.0-windows\$($manifest.entryAssembly)"
    if ((Get-FileHash -LiteralPath $entry).Hash -ne (Get-FileHash -LiteralPath $built).Hash) {
        throw 'The development copy is stale. Retry with -Isolated.'
    }
    $test = Join-Path $root 'packages\test'
    [void][IO.Directory]::CreateDirectory($test)
    $name = "GitManager-$($manifest.version)-AE0.81-test-$Build.zip"
    $target = Join-Path $test $name
    if (Test-Path -LiteralPath $target) { throw 'Choose a new test build ID.' }
    $files = @('plugin.json', 'Editors.GitManager.dll', 'Editors.GitManager.deps.json')
    $inputFolder = Join-Path $stage 'input\git-manager'
    [void][IO.Directory]::CreateDirectory($inputFolder)
    foreach ($file in $files) { Copy-Item -LiteralPath (Join-Path $folder $file) -Destination $inputFolder }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $draft = Join-Path $stage $name
    [IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $stage 'input'),$draft)
    $unpacked = Join-Path $stage 'unpacked'
    [IO.Compression.ZipFile]::ExtractToDirectory($draft,$unpacked)
    $plugin = Join-Path $unpacked 'git-manager'
    if (@(Get-ChildItem -LiteralPath $unpacked -File -Recurse).Count -ne $files.Count) { throw 'Unexpected file count.' }
    foreach ($file in $files) {
        $expected = (Get-FileHash -LiteralPath (Join-Path $folder $file)).Hash
        if ($expected -ne (Get-FileHash -LiteralPath (Join-Path $plugin $file)).Hash) { throw "Mismatch: $file" }
    }
    $preview = Join-Path $stage 'preview'
    dotnet Test.GitManager.Host/bin/Release/net10.0-windows/Test.GitManager.Host.dll $plugin $preview
    if ($LASTEXITCODE) { throw 'AE folder plugin verification failed.' }
    [IO.File]::Copy($draft, $target, $false)
    if ((Get-FileHash -LiteralPath $draft).Hash -ne (Get-FileHash -LiteralPath $target).Hash) { throw 'Archive mismatch.' }
    Write-Output "Preview $preview"
    Write-Output "Package $target"
    Write-Output "SHA256 $((Get-FileHash -LiteralPath $target).Hash)"
} finally {
    Pop-Location
}
