#Requires -Version 7.0
# A fresh local Git repository and a Warhammer 3 folder project. Does not start AE.
$ErrorActionPreference = 'Stop'
$parent = Join-Path (Split-Path -Parent $PSScriptRoot) ('.local\demo-' + [guid]::NewGuid().ToString('N').Substring(0,8))
$folder = Join-Path $parent 'JadeGuard'
if (Test-Path -LiteralPath $parent) { throw 'The sample destination already exists.' }
$git = (Get-Command git.exe -CommandType Application | Select-Object -First 1).Source
[void][IO.Directory]::CreateDirectory($folder)
function Invoke-DemoGit([string[]]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new($git)
    $start.WorkingDirectory = $folder
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    foreach ($key in @($start.Environment.Keys)) {
        if ($key.StartsWith('GIT_', [StringComparison]::OrdinalIgnoreCase)) { [void]$start.Environment.Remove($key) }
    }
    $start.Environment['GIT_CONFIG_GLOBAL'] = 'NUL'
    $start.Environment['GIT_TERMINAL_PROMPT'] = '0'
    foreach ($arg in $Arguments) { $start.ArgumentList.Add($arg) }
    $child = [Diagnostics.Process]::Start($start)
    try {
        $output = $child.StandardOutput.ReadToEnd().Trim()
        $child.WaitForExit()
        if ($child.ExitCode) { throw "Sample Git command failed: $($Arguments[0])" }
        if ($output) { $output }
    } finally { $child.Dispose() }
}

Invoke-DemoGit @('init','-q','-b','main')
$actual = Invoke-DemoGit @('rev-parse','--show-toplevel')
if ([IO.Path]::GetFullPath($actual) -ne $folder) { throw 'Unexpected Git worktree.' }
Invoke-DemoGit @('config','--local','user.name','AE Demo')
Invoke-DemoGit @('config','--local','user.email','demo@example.invalid')
Invoke-DemoGit @('config','--local','commit.gpgsign','false')
Invoke-DemoGit @('config','--local','core.hooksPath','.git/disabled')
Invoke-DemoGit @('config','--local','core.autocrlf','false')
# Keep the machine-specific build path out of the sample history.
[IO.File]::AppendAllText((Join-Path $folder '.git\info\exclude'), [Environment]::NewLine + '/aeproject.json' + [Environment]::NewLine)
@{
    SaveLocationPath = Join-Path $parent 'JadeGuard.pack'
    Game = 'Warhammer3'
    EnablePackFileCorruptionDetection = $true
    IgnoredFilesWhenSerializing = @('aeproject.json')
    ExcludedPaths = @('.git')
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $folder 'aeproject.json') -Encoding utf8NoBOM
$unit = Join-Path $folder 'armour.lua'
function Write-DemoArmour([int]$Value) {
    [IO.File]::WriteAllText($unit, "return { armour = $Value }" + [char]10)
}
Write-DemoArmour 70
Invoke-DemoGit @('add','--','armour.lua')
Invoke-DemoGit @('commit','-qm','玉龙卫初版')
Invoke-DemoGit @('tag','--no-sign','v1.0')
Invoke-DemoGit @('switch','-qc','balance/jade')
Write-DemoArmour 100
[IO.File]::WriteAllText((Join-Path $folder 'guards.lua'), 'return { guards = 4 }' + [char]10)
Invoke-DemoGit @('add','--','armour.lua','guards.lua')
Invoke-DemoGit @('commit','-qm','试验分支增加守卫并提高护甲')
Invoke-DemoGit @('switch','-q','main')
Write-DemoArmour 80
Invoke-DemoGit @('commit','-qam','主分支调整护甲')
Write-DemoArmour 95
Invoke-DemoGit @('stash','push','-q','-m','备用护甲数值')
if ((Invoke-DemoGit @('status','--porcelain')) -or (Invoke-DemoGit @('remote'))) { throw 'Unexpected repository state.' }
Write-Output $folder
