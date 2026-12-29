# Publishes Jaci's RS-PvP build to her Dalamud custom repo.
# One command: rebuilds Release, copies the packaged zip into dist-repo\RotationSolver-PvP.zip,
# rewrites pluginmaster.json from the built manifest (bland listing: no tags, icon, or changelog),
# commits those files on jaci-pvp-lb, and pushes to jaci/main and jaci/jaci-pvp-lb.
#
# To ship an update, first raise the version in RotationSolver\RotationSolver.csproj
# (Version / AssemblyVersion / FileVersion), then run:  powershell -ExecutionPolicy Bypass -File .\publish-repo.ps1
$ErrorActionPreference = 'Stop'
$repo = 'D:\DalamudPlugins\RotationSolverReborn'
$branch = 'jaci-pvp-lb'
$repoUrl = 'https://github.com/jaci-ai/RS-PvP'
$download = 'https://raw.githubusercontent.com/jaci-ai/RS-PvP/main/dist-repo/RotationSolver-PvP.zip'
Set-Location $repo

function Fail([string]$message) {
    Write-Host $message -ForegroundColor Red
    exit 1
}

$current = (git rev-parse --abbrev-ref HEAD).Trim()
if ($current -ne $branch) { Fail "Current branch is $current, expected $branch. Run: git checkout $branch" }

Write-Host 'Building Release...'
dotnet build RotationSolver\RotationSolver.csproj -c Release
if ($LASTEXITCODE -ne 0) { Fail 'Build failed. Nothing was published.' }

$zip = Join-Path $repo 'bin\Release\RotationSolver\latest.zip'
$builtManifest = Join-Path $repo 'bin\Release\RotationSolver\RotationSolver.json'
if (-not (Test-Path $zip)) { Fail "Packaged zip not found: $zip" }

Add-Type -AssemblyName System.IO.Compression.FileSystem
$z = [IO.Compression.ZipFile]::OpenRead($zip)
$names = $z.Entries | ForEach-Object { $_.FullName }
$z.Dispose()
foreach ($needed in 'RotationSolver.dll', 'RotationSolver.json') {
    if ($names -notcontains $needed) { Fail "$needed is missing from the root of $zip. Nothing was published." }
}

$distDir = Join-Path $repo 'dist-repo'
New-Item -ItemType Directory -Force -Path $distDir | Out-Null
Copy-Item $zip (Join-Path $distDir 'RotationSolver-PvP.zip') -Force

$m = Get-Content $builtManifest -Raw -Encoding UTF8 | ConvertFrom-Json
$entry = [ordered]@{
    Author               = $m.Author
    Name                 = $m.Name
    Punchline            = $m.Punchline
    Description          = $m.Description
    InternalName         = $m.InternalName
    AssemblyVersion      = $m.AssemblyVersion
    RepoUrl              = $repoUrl
    ApplicableVersion    = 'any'
    DalamudApiLevel      = $m.DalamudApiLevel
    IsHide               = $false
    IsTestingExclusive   = $false
    DownloadLinkInstall  = $download
    DownloadLinkUpdate   = $download
    DownloadLinkTesting  = $download
}
$json = ConvertTo-Json -InputObject @($entry) -Depth 6
[IO.File]::WriteAllText((Join-Path $repo 'pluginmaster.json'), $json + "`r`n", (New-Object Text.UTF8Encoding($false)))
Write-Host "pluginmaster.json now lists $($m.Name) $($m.AssemblyVersion)" -ForegroundColor Green

git add -A -- README.md manifest.json pluginmaster.json publish-repo.ps1 dist-repo RotationSolver/RotationSolver.json RotationSolver/RotationSolver.csproj .github CONTRIBUTING.md crowdin.yml
if ($LASTEXITCODE -ne 0) { Fail 'git add failed.' }
$staged = git diff --cached --name-only
if ($staged) {
    git commit -m "Publish $($m.Name) $($m.AssemblyVersion)"
    if ($LASTEXITCODE -ne 0) { Fail 'git commit failed.' }
} else {
    Write-Host 'No changes to commit; pushing current HEAD anyway.'
}

git push jaci "$($branch):main"
if ($LASTEXITCODE -ne 0) { Fail 'Push to jaci/main failed.' }
git push jaci $branch
if ($LASTEXITCODE -ne 0) { Fail 'Push to jaci/jaci-pvp-lb failed.' }

Write-Host 'Published. Dalamud custom repo URL:' -ForegroundColor Green
Write-Host 'https://raw.githubusercontent.com/jaci-ai/RS-PvP/main/pluginmaster.json'
