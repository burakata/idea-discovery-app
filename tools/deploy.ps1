# Deploys a published build to the server, from this Windows machine.
# It picks a commit whose CI "Publish images" job succeeded (the newest on main
# by default), copies that commit's deploy files to ~/idea-discovery/ on the
# server and runs ./update.sh <sha> there. See docs/deployment.md section 8.
# Settings: tools/deploy.local.psd1 (copy tools/deploy.example.psd1), or the
# environment variables IDR_DEPLOY_HOST, IDR_DEPLOY_USER, IDR_DEPLOY_SSH_CONFIG.
# Run from anywhere (Windows PowerShell 5.1):
#   powershell -File tools/deploy.ps1 [-Commit <sha>] [-DryRun]
# -DryRun does the checks and prints the plan, and changes nothing.
param(
  [string]$Commit = '',
  [switch]$DryRun
)
$ErrorActionPreference = 'Stop'

# The files copied to the server: exactly the list docs/deployment.md section 8 copies.
$DeployFiles = @(
  'deploy/update.sh',
  'deploy/rollback.sh',
  'deploy/cleanup.sh',
  'deploy/delete-person.sql',
  'deploy/delete-project.sql',
  'deploy/lib.sh',
  'deploy/docker-compose.yml',
  'deploy/.env.example'
)
$Scripts = @('update.sh', 'rollback.sh', 'cleanup.sh', 'lib.sh')
$NamePattern = '^[A-Za-z0-9][A-Za-z0-9._-]*$'
# The one repository whose CI decides what counts as "published".
$Repo = 'burakata/idea-discovery-app'
$Tools = @{}

function Resolve-Tool {
  # Prefers Windows' own tool over whatever comes first on PATH (Git Bash puts
  # Git's GNU tar and ssh first, which read C:\ as a host and skip the ssh-agent).
  param([string]$Name, [string]$WindowsPath)
  if ($WindowsPath -and (Test-Path -LiteralPath $WindowsPath -PathType Leaf)) { return $WindowsPath }
  $cmd = Get-Command $Name -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
  if (-not $cmd) { throw "$Name was not found (looked in $WindowsPath and on PATH)." }
  return $cmd.Source
}

function Invoke-Native {
  # Runs an executable and throws when it fails. With -Capture returns its
  # output lines; otherwise the output streams live to the console.
  param([string]$Exe, [string[]]$CmdArgs, [switch]$Capture, [string]$What = '')
  if ($What -eq '') { $What = "$Exe $($CmdArgs[0])" }
  if ($Capture) {
    $out = & $Exe @CmdArgs
  } else {
    & $Exe @CmdArgs | Out-Host
  }
  if ($LASTEXITCODE -ne 0) { throw "$What failed (exit code $LASTEXITCODE)." }
  if ($Capture) { return @($out) }
}

function Get-DeploySettings {
  param([string]$Root)
  $cfg = @{ Host = ''; User = ''; SshConfig = '' }
  $file = Join-Path $Root 'tools/deploy.local.psd1'
  if (Test-Path -LiteralPath $file) {
    $data = Import-PowerShellDataFile -LiteralPath $file
    foreach ($k in @('Host', 'User', 'SshConfig')) {
      if ($data.ContainsKey($k) -and $data[$k]) { $cfg[$k] = [string]$data[$k] }
    }
  }
  $map = @{ Host = 'IDR_DEPLOY_HOST'; User = 'IDR_DEPLOY_USER'; SshConfig = 'IDR_DEPLOY_SSH_CONFIG' }
  foreach ($k in $map.Keys) {
    $v = [Environment]::GetEnvironmentVariable($map[$k])
    if ($v) { $cfg[$k] = $v }
  }
  if (-not $cfg.Host) {
    throw 'No server set. Copy tools/deploy.example.psd1 to tools/deploy.local.psd1 and fill it in, or set IDR_DEPLOY_HOST (and optionally IDR_DEPLOY_USER, IDR_DEPLOY_SSH_CONFIG).'
  }
  if ($cfg.Host -notmatch $NamePattern) { throw 'Host may only contain letters, digits, dots, hyphens and underscores.' }
  if ($cfg.User -and $cfg.User -notmatch $NamePattern) { throw 'User may only contain letters, digits, dots, hyphens and underscores.' }
  if ($cfg.SshConfig -and -not (Test-Path -LiteralPath $cfg.SshConfig -PathType Leaf)) {
    throw "The ssh config file does not exist: $($cfg.SshConfig)"
  }
  return $cfg
}

function Get-RunState {
  # Says whether a commit on main was published by CI, and if not, why not.
  param([string]$Sha)
  $json = (Invoke-Native -Exe 'gh' -CmdArgs @('run', 'list', '--workflow', 'ci.yml', '--branch', 'main', '--event', 'push', '--commit', $Sha, '--json', 'databaseId,status,conclusion', '--repo', $Repo) -Capture) -join "`n"
  $runs = @()
  if ($json.Trim()) { $parsed = $json | ConvertFrom-Json; $runs = @($parsed) }
  if ($runs.Count -eq 0) { return @{ Deployable = $false; Reason = 'no CI run on main yet' } }
  $publishFailed = $false
  foreach ($r in $runs) {
    if ($r.status -ne 'completed' -or $r.conclusion -ne 'success') { continue }
    $jobsJson = (Invoke-Native -Exe 'gh' -CmdArgs @('run', 'view', [string]$r.databaseId, '--json', 'jobs', '--repo', $Repo) -Capture) -join "`n"
    $jobs = @(($jobsJson | ConvertFrom-Json).jobs)
    $pub = @($jobs | Where-Object { $_.name -eq 'Publish images' })
    if ($pub.Count -gt 0 -and $pub[0].conclusion -eq 'success') { return @{ Deployable = $true; Reason = '' } }
    $publishFailed = $true
  }
  if ($publishFailed) { return @{ Deployable = $false; Reason = 'the Publish images job did not succeed' } }
  if (@($runs | Where-Object { $_.status -ne 'completed' }).Count -gt 0) { return @{ Deployable = $false; Reason = 'CI is still running' } }
  if (@($runs | Where-Object { $_.conclusion -eq 'cancelled' }).Count -gt 0) { return @{ Deployable = $false; Reason = 'the CI run was cancelled' } }
  return @{ Deployable = $false; Reason = 'the CI run failed' }
}

function Test-GitAncestor {
  param([string]$Root, [string]$Older, [string]$Newer)
  & git -C $Root merge-base --is-ancestor $Older $Newer
  return ($LASTEXITCODE -eq 0)
}

function Get-CommitInfo {
  param([string]$Root, [string]$Sha)
  $line = (Invoke-Native -Exe 'git' -CmdArgs @('-C', $Root, 'log', '-1', '--format=%cs|%s', $Sha) -Capture) -join ''
  $i = $line.IndexOf('|')
  return @{ Date = $line.Substring(0, $i); Subject = $line.Substring($i + 1) }
}

function Select-DeployCommit {
  param([string]$Root, [string]$Requested)
  if ($Requested) {
    if ($Requested -notmatch '^[0-9a-fA-F]{7,40}$') { throw '-Commit must be 7 to 40 hex characters.' }
    $full = ''
    & git -C $Root rev-parse --verify --quiet "${Requested}^{commit}" | ForEach-Object { $full = $_ }
    if ($LASTEXITCODE -ne 0 -or -not $full) { throw "No commit $Requested in this repository." }
    if (-not (Test-GitAncestor -Root $Root -Older $full -Newer 'origin/main')) {
      throw "Commit $Requested is not on main. Only commits merged to main are published; commits from a pull request are deployed through their merge commit."
    }
    $state = Get-RunState -Sha $full
    if (-not $state.Deployable) {
      $extra = ''
      if ($state.Reason -eq 'no CI run on main yet') { $extra = ' Commits from a pull request are deployed through their merge commit.' }
      throw "Commit $full cannot be deployed: $($state.Reason).$extra"
    }
    return $full
  }
  $shas = @(Invoke-Native -Exe 'git' -CmdArgs @('-C', $Root, 'rev-list', '--first-parent', '-n', '30', 'origin/main') -Capture)
  foreach ($sha in $shas) {
    $state = Get-RunState -Sha $sha
    if ($state.Deployable) { return $sha }
    $info = Get-CommitInfo -Root $Root -Sha $sha
    Write-Host "Skipped $($sha.Substring(0, 7)) ($($info.Subject)): $($state.Reason)."
  }
  throw 'None of the newest 30 commits on main has published images. Wait for CI, or check GitHub Actions.'
}

function Invoke-Main {
  foreach ($tool in @('git', 'gh')) {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool was not found on PATH." }
  }
  $sys = $env:SystemRoot
  $Tools['tar'] = Resolve-Tool -Name 'tar' -WindowsPath (Join-Path $sys 'System32\tar.exe')
  $Tools['ssh'] = Resolve-Tool -Name 'ssh' -WindowsPath (Join-Path $sys 'System32\OpenSSH\ssh.exe')
  $Tools['scp'] = Resolve-Tool -Name 'scp' -WindowsPath (Join-Path $sys 'System32\OpenSSH\scp.exe')
  $root = (& git -C $PSScriptRoot rev-parse --show-toplevel)
  if ($LASTEXITCODE -ne 0) { throw 'This script must run inside the repository.' }
  $root = $root.Trim()

  $origin = ((& git -C $root remote get-url origin) -join '').Trim()
  if ($LASTEXITCODE -ne 0) { throw 'This repository has no remote called origin.' }
  $okOrigins = @("https://github.com/$Repo", "https://github.com/$Repo.git", "git@github.com:$Repo", "git@github.com:$Repo.git")
  if ($okOrigins -cnotcontains $origin) {
    throw "origin is $origin, not github.com/$Repo. Deploys only use builds published by $Repo; with another origin (a fork) the script could not tell what was published."
  }

  $cfg = Get-DeploySettings -Root $root
  $target = $cfg.Host
  if ($cfg.User) { $target = "$($cfg.User)@$($cfg.Host)" }
  $sshOpts = @('-o', 'ConnectTimeout=15')
  if ($cfg.SshConfig) { $sshOpts = @('-F', $cfg.SshConfig) + $sshOpts }
  # ssh only: -n keeps ssh from reading this script's stdin (scp has no -n).
  $sshOnlyOpts = @('-n') + $sshOpts

  Push-Location $root
  $tmp = Join-Path $env:TEMP ('idr-deploy-' + [guid]::NewGuid().ToString('N'))
  try {
    $null = & gh auth status
    if ($LASTEXITCODE -ne 0) { throw 'gh is not signed in. Run: gh auth login' }

    Invoke-Native -Exe 'git' -CmdArgs @('fetch', 'origin', 'main') -What 'git fetch origin main'
    $sha = Select-DeployCommit -Root $root -Requested $Commit
    if ($sha -notmatch '^[0-9a-f]{40}$') { throw "Unexpected commit id: $sha" }
    $short = $sha.Substring(0, 12)
    $info = Get-CommitInfo -Root $root -Sha $sha

    # Deploy files come from the commit itself, never from the working folder.
    $null = New-Item -ItemType Directory -Path $tmp
    $tarFile = Join-Path $tmp 'deploy.tar'
    $out = Join-Path $tmp 'out'
    $null = New-Item -ItemType Directory -Path $out
    Invoke-Native -Exe 'git' -CmdArgs (@('-C', $root, 'archive', "--output=$tarFile", $sha) + $DeployFiles) -What 'git archive'
    # Relative paths from inside the temp folder, so even a GNU tar never sees a drive letter.
    Push-Location $tmp
    try {
      Invoke-Native -Exe $Tools['tar'] -CmdArgs @('-xf', 'deploy.tar', '-C', 'out') -What 'tar'
    } finally {
      Pop-Location
    }
    foreach ($p in $DeployFiles) {
      $f = Join-Path $out ($p -replace '/', '\')
      if (-not (Test-Path -LiteralPath $f)) { throw "$p is missing from commit $short." }
      $got = (Invoke-Native -Exe 'git' -CmdArgs @('-C', $root, 'hash-object', '--no-filters', $f) -Capture) -join ''
      $want = (Invoke-Native -Exe 'git' -CmdArgs @('-C', $root, 'rev-parse', "${sha}:$p") -Capture) -join ''
      if ($got.Trim() -ne $want.Trim()) { throw "$p does not match the commit after extraction." }
      if ([IO.File]::ReadAllBytes($f) -contains 13) { throw "$p contains carriage returns; the server's shell would fail on it." }
    }

    # Read-only look at the server. The .env is only tested for existing, never read.
    $check = 'echo env=$(test -f ~/idea-discovery/.env && echo yes || echo no); ' +
      'echo sqlite3=$(command -v sqlite3 >/dev/null 2>&1 && echo yes || echo no); ' +
      'echo docker=$(docker info >/dev/null 2>&1 && echo yes || echo no); ' +
      'echo image=$(docker ps --filter label=com.docker.compose.project=idea-discovery --filter label=com.docker.compose.service=api --format ''{{.Image}}'' 2>/dev/null | head -n 1)'
    $lines = Invoke-Native -Exe $Tools['ssh'] -CmdArgs ($sshOnlyOpts + @($target, $check)) -Capture -What "ssh to $target"
    $state = @{}
    foreach ($l in $lines) {
      if ($l -match '^(env|sqlite3|docker|image)=(.*)$') { $state[$Matches[1]] = $Matches[2].Trim() }
    }
    if ($state['env'] -ne 'yes') { throw "There is no ~/idea-discovery/.env on the server. First-time setup is docs/deployment.md sections 6-7." }
    if ($state['sqlite3'] -ne 'yes') { throw 'The server needs the sqlite3 tool (rollback.sh and cleanup.sh use it). Install it on the server with: sudo apt install -y sqlite3' }
    if ($state['docker'] -ne 'yes') { throw 'Docker is not reachable on the server for this user.' }

    $running = ''
    $runningNote = 'unknown'
    $image = $state['image']
    if ($image -and $image.Contains(':')) {
      $tag = $image.Substring($image.LastIndexOf(':') + 1)
      if ($tag -match '^[0-9a-f]{40}$') { $running = $tag }
    }
    if ($running) {
      if ($running -eq $sha) { throw "The server already runs $sha." }
      $known = ''
      & git -C $root rev-parse --verify --quiet "${running}^{commit}" | ForEach-Object { $known = $_ }
      if ($known) {
        if (Test-GitAncestor -Root $root -Older $sha -Newer $running) {
          throw "Commit $short is older than the running build. Going back is a rollback, done on the server with rollback.sh; see docs/deployment.md section 8 (Roll back)."
        }
        $runInfo = Get-CommitInfo -Root $root -Sha $running
        $runningNote = "$running ($($runInfo.Subject))"
      } else {
        $runningNote = "$running (not in this checkout; carrying on)"
      }
    } else {
      Write-Host 'Note: the running build could not be determined; carrying on.'
    }

    $names = ($DeployFiles | ForEach-Object { Split-Path $_ -Leaf }) -join ', '
    Write-Host ''
    Write-Host "Server:        $target"
    Write-Host "Running now:   $runningNote"
    Write-Host "Deploying:     $sha"
    Write-Host "               $($info.Subject) ($($info.Date))"
    Write-Host "Files to copy: $names  (to ~/idea-discovery/)"
    Write-Host 'Commands:      scp the files to ~/idea-discovery/.incoming/, move them into place,'
    Write-Host "               then on the server: ./update.sh $sha"
    Write-Host ''
    if ($DryRun) {
      Write-Host 'Dry run: nothing was changed.'
      return
    }
    $answer = Read-Host "Type yes to deploy $short"
    if ($answer -cne 'yes') {
      Write-Host 'Stopped. Nothing was changed.'
      return
    }

    # a. Fresh private folder for the incoming files.
    try {
      Invoke-Native -Exe $Tools['ssh'] -CmdArgs ($sshOnlyOpts + @($target, 'rm -rf ~/idea-discovery/.incoming && mkdir -m 700 ~/idea-discovery/.incoming')) -What 'Preparing the server folder'
      # b. Copy the files one by one, from inside the extraction folder so no drive letter looks like a host.
      $names = $DeployFiles | ForEach-Object { 'deploy\' + (Split-Path $_ -Leaf) }
      Push-Location $out
      try {
        Invoke-Native -Exe $Tools['scp'] -CmdArgs ($sshOpts + $names + @("${target}:idea-discovery/.incoming/")) -What 'scp'
      } finally {
        Pop-Location
      }
    } catch {
      throw "$($_.Exception.Message) Nothing was changed on the running build."
    }

    # c. Move into place and update. Output streams live.
    $moves = ($DeployFiles | ForEach-Object { $n = Split-Path $_ -Leaf; "mv .incoming/$n $n" }) -join ' && '
    $remote = "cd ~/idea-discovery && $moves && rmdir .incoming && chmod +x " + ($Scripts -join ' ') + " && ./update.sh $sha"
    try {
      Invoke-Native -Exe $Tools['ssh'] -CmdArgs ($sshOnlyOpts + @($target, $remote)) -What 'The update on the server'
    } catch {
      $back = 'the previous tag update.sh printed'
      if ($running) { $back = $running }
      Write-Host ''
      Write-Host "ERROR: $($_.Exception.Message)"
      Write-Host 'Follow the last lines update.sh printed. If they show no update.sh step at all, it never ran and nothing changed.'
      Write-Host 'If it stopped at step 3/5 or earlier, nothing was switched. If the API is stopped, start it on the server:'
      Write-Host "  ssh $target"
      Write-Host '  cd ~/idea-discovery && docker compose up -d'
      Write-Host 'If it reached step 4/5 or 5/5, go back on the server:'
      Write-Host "  cd ~/idea-discovery && ./rollback.sh $back"
      Write-Host 'More in docs/deployment.md section 8.'
      throw 'Deploy did not finish.'
    }
    Write-Host ''
    Write-Host "Deployed $sha"
    if ($running) { Write-Host "To go back: ssh $target, cd ~/idea-discovery, ./rollback.sh $running" }
  } finally {
    Pop-Location
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
  }
}

try {
  Invoke-Main
} catch {
  Write-Host "ERROR: $($_.Exception.Message)"
  exit 1
}
