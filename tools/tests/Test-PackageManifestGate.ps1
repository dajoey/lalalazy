# Plain assertions (no Pester) for the fail-closed Dalamud manifest-contract gate in
# tools/Package-Plugin.ps1 (tools/check-dalamud-manifest.py).
# Runs the REAL packager against scratch git repos (stubbed dotnet, bare sibling origin,
# -NoRelease) and confirms that:
#   A. A built manifest violating InternalName aborts Package-Plugin.ps1 before commit/push.
#   B. A sabotaged zip manifest lacking matching RepoUrl (simulating a RepoUrl-stamping
#      regression) aborts Package-Plugin.ps1 before commit/push.
#   C. A missing check-dalamud-manifest.py gate script fails closed before commit/push.
#   D. A valid built manifest passes the gate, commits, and pushes to origin/main.
# Run: powershell -NoProfile -ExecutionPolicy Bypass -File tools/tests/Test-PackageManifestGate.ps1
$ErrorActionPreference = 'Stop'

$repoTools  = Split-Path $PSScriptRoot -Parent
$realScript = Join-Path $repoTools 'Package-Plugin.ps1'
$realLinks  = Join-Path $repoTools 'PackageLinks.ps1'
$realGate   = Join-Path $repoTools 'check-dalamud-manifest.py'
$fail = 0
function Check($name, $actual, $expected) {
    if ("$actual" -ceq "$expected") { Write-Host "PASS $name" } else { Write-Host "FAIL $name`n  expected $expected`n  actual   $actual"; $script:fail++ }
}
function CheckTrue($name, $cond) {
    if ($cond) { Write-Host "PASS $name" } else { Write-Host "FAIL $name"; $script:fail++ }
}

$scratchList = @()
function New-ScratchRepo {
    param(
        [string]$BuiltInternalName = 'GuardProbe',
        [object]$BuiltApiLevel = 10,
        [switch]$OmitGateScript,
        [switch]$SabotageRepoUrlStamp
    )
    $scratch = Join-Path ([IO.Path]::GetTempPath()) ("lala-manifestgate-test-" + [IO.Path]::GetRandomFileName())
    $script:scratchList += $scratch
    $root = Join-Path $scratch 'src\GuardProbe'
    New-Item -ItemType Directory -Force -Path (Join-Path $scratch 'tools\tests'), $root, (Join-Path $scratch 'stub') | Out-Null

    $packagerDest = Join-Path $scratch 'tools\Package-Plugin.ps1'
    if ($SabotageRepoUrlStamp) {
        $raw = [IO.File]::ReadAllText($realScript, [Text.Encoding]::UTF8)
        # Sabotage the RepoUrl stamped into the zip so it ships the stale repo-root URL
        # while pluginmaster.json advertises .../tree/main/src/GuardProbe.
        $sabotaged = $raw.Replace('$manifest.RepoUrl = $repoUrl', '$manifest.RepoUrl = "https://github.com/dajoey/lalalazy"')
        $sabotaged = $sabotaged.Replace(
            '$manifest | Add-Member -NotePropertyName RepoUrl -NotePropertyValue $repoUrl',
            '$manifest | Add-Member -NotePropertyName RepoUrl -NotePropertyValue "https://github.com/dajoey/lalalazy"'
        )
        [IO.File]::WriteAllText($packagerDest, $sabotaged, [Text.UTF8Encoding]::new($true))
    } else {
        Copy-Item $realScript $packagerDest
    }
    Copy-Item $realLinks (Join-Path $scratch 'tools\PackageLinks.ps1')
    if (-not $OmitGateScript) {
        Copy-Item $realGate (Join-Path $scratch 'tools\check-dalamud-manifest.py')
    }

    $utf8 = [Text.UTF8Encoding]::new($false)
    [IO.File]::WriteAllText((Join-Path $scratch '.gitignore'), ".vs/`nbin/`nobj/`nlib/`nstub/`ntools/`n", $utf8)
    $masterRepoUrl = 'https://github.com/dajoey/lalalazy/tree/main/src/GuardProbe'
    $other = '{"InternalName":"OtherPlugin","AssemblyVersion":"0.0.1.0","Author":"t","Name":"OtherPlugin","Punchline":"p","Description":"d","DalamudApiLevel":10,"Tags":[],"CategoryTags":[],"IconUrl":"","DownloadLinkInstall":"","DownloadLinkUpdate":"","DownloadLinkTesting":"","RepoUrl":"https://github.com/dajoey/lalalazy/tree/main/src/OtherPlugin"}'
    $probe = '{"InternalName":"GuardProbe","AssemblyVersion":"0.0.1.0","Author":"t","Name":"GuardProbe","Punchline":"p","Description":"d","DalamudApiLevel":10,"Tags":[],"CategoryTags":[],"IconUrl":"","DownloadLinkInstall":"","DownloadLinkUpdate":"","DownloadLinkTesting":"","RepoUrl":"' + $masterRepoUrl + '"}'
    [IO.File]::WriteAllText((Join-Path $scratch 'pluginmaster.json'), "[$other,$probe]", $utf8)
    [IO.File]::WriteAllText((Join-Path $scratch 'README.md'), "# scratch`n", $utf8)
    New-Item -ItemType Directory -Force -Path (Join-Path $scratch 'plugins\OtherPlugin\latest') | Out-Null
    [IO.File]::WriteAllText((Join-Path $scratch 'plugins\OtherPlugin\latest\OtherPlugin.json'), '{"AssemblyVersion":"0.0.1.0"}', $utf8)
    [IO.File]::WriteAllText((Join-Path $root 'GuardProbe.csproj'), @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <Version>0.0.1.0</Version>
  </PropertyGroup>
</Project>
"@, $utf8)

    $apiPart = if ($null -eq $BuiltApiLevel) { '' } else { ',"DalamudApiLevel":' + $BuiltApiLevel }
    $built = '{"InternalName":"' + $BuiltInternalName + '","AssemblyVersion":"0.0.2.0","Author":"Test Author","Name":"GuardProbe","Punchline":"probe","Description":"probe"' + $apiPart + '}'
    [IO.File]::WriteAllText((Join-Path $scratch 'stub\built-manifest.json'), $built, $utf8)

    $stubPs1 = Join-Path $scratch 'stub\dotnet-build.ps1'
    [IO.File]::WriteAllText($stubPs1, @"
`$out = Join-Path '$root' 'bin\Release'
New-Item -ItemType Directory -Force -Path `$out | Out-Null
Copy-Item (Join-Path '$scratch' 'stub\built-manifest.json') (Join-Path `$out 'GuardProbe.json') -Force
Set-Content -Path (Join-Path `$out 'GuardProbe.dll') -Value 'stub dll'
"@)
    [IO.File]::WriteAllText((Join-Path $scratch 'stub\dotnet.cmd'), "@echo off`r`npowershell -NoProfile -ExecutionPolicy Bypass -File `"$stubPs1`"`r`nexit /b %ERRORLEVEL%`r`n")
    $env:Path = "$(Join-Path $scratch 'stub');$env:Path"

    git -C $scratch init | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "scratch git init failed" }
    git -C $scratch config user.name 'Manifest Gate Test'
    git -C $scratch config user.email 'manifest-gate-test@example.invalid'
    git -C $scratch config core.autocrlf false
    git -C $scratch add -- .gitignore pluginmaster.json README.md src/GuardProbe/GuardProbe.csproj plugins/OtherPlugin/latest/OtherPlugin.json
    if ($LASTEXITCODE -ne 0) { throw "scratch git add failed" }
    git -C $scratch commit -q -m 'initial'
    if ($LASTEXITCODE -ne 0) { throw "scratch git commit failed" }
    git -C $scratch branch -M main
    $origin = "$scratch-origin.git"
    git init --bare --quiet $origin
    if ($LASTEXITCODE -ne 0) { throw "scratch bare origin failed" }
    git -C $scratch remote add origin $origin
    git -C $scratch push --quiet origin main
    if ($LASTEXITCODE -ne 0) { throw "scratch initial push failed" }

    [IO.File]::WriteAllText((Join-Path $root 'GuardProbe.csproj'), @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <Version>0.0.2.0</Version>
  </PropertyGroup>
</Project>
"@, $utf8)
    return $scratch
}

function Invoke-Packager([string]$Scratch) {
    $env:LALA_PREDIRT_SEAL = "$Scratch-no-such-run-state\pre-dirty.txt"
    $script:caught = $null
    try { & (Join-Path $Scratch 'tools\Package-Plugin.ps1') -PluginName GuardProbe -Channel testing -NoRelease } catch { $script:caught = $_ }
}

try {
    Write-Host '=== Case A: mismatched InternalName in built zip manifest aborts before commit/push ==='
    $s = New-ScratchRepo -BuiltInternalName 'WrongPlugin'
    $initSha = (git -C $s rev-parse HEAD)
    Invoke-Packager -Scratch $s
    $msg = if ($script:caught) { $script:caught.Exception.Message } else { '' }
    CheckTrue 'A: packager refused' ($null -ne $script:caught)
    CheckTrue 'A: refusal cites InternalName' ($msg -match 'InternalName')
    Check 'A: no release commit made' "$(git -C $s rev-list --count HEAD)" '1'
    Check 'A: origin/main untouched' "$(git -C $s rev-parse origin/main)" $initSha

    Write-Host '=== Case B: sabotaged zip RepoUrl (repo-root mismatch) aborts before commit/push ==='
    $s = New-ScratchRepo -SabotageRepoUrlStamp
    $initSha = (git -C $s rev-parse HEAD)
    Invoke-Packager -Scratch $s
    $msg = if ($script:caught) { $script:caught.Exception.Message } else { '' }
    CheckTrue 'B: packager refused' ($null -ne $script:caught)
    CheckTrue 'B: refusal cites RepoUrl' ($msg -match 'RepoUrl')
    Check 'B: no release commit made' "$(git -C $s rev-list --count HEAD)" '1'
    Check 'B: origin/main untouched' "$(git -C $s rev-parse origin/main)" $initSha

    Write-Host '=== Case C: missing check-dalamud-manifest.py fails closed before commit/push ==='
    $s = New-ScratchRepo -OmitGateScript
    $initSha = (git -C $s rev-parse HEAD)
    Invoke-Packager -Scratch $s
    $msg = if ($script:caught) { $script:caught.Exception.Message } else { '' }
    CheckTrue 'C: packager refused fail-closed' ($null -ne $script:caught)
    CheckTrue 'C: refusal names missing gate' ($msg -match 'check-dalamud-manifest\.py|manifest gate missing')
    Check 'C: no release commit made' "$(git -C $s rev-list --count HEAD)" '1'
    Check 'C: origin/main untouched' "$(git -C $s rev-parse origin/main)" $initSha

    Write-Host '=== Case D: valid manifest passes gate, commits, and pushes ==='
    $s = New-ScratchRepo
    Invoke-Packager -Scratch $s
    CheckTrue 'D: packager succeeded' ($null -eq $script:caught)
    if ($script:caught) { Write-Host "  error: $($script:caught.Exception.Message)" }
    Check 'D: release commit created' "$(git -C $s rev-list --count HEAD)" '2'
    Check 'D: origin/main == HEAD' "$(git -C $s rev-parse origin/main)" "$(git -C $s rev-parse HEAD)"
} finally {
    Remove-Item Env:\LALA_PREDIRT_SEAL -ErrorAction SilentlyContinue
    foreach ($s in $scratchList) {
        Remove-Item -Recurse -Force @($s, "$s-origin.git", "$s-no-such-run-state") -ErrorAction SilentlyContinue
    }
}

if ($fail) { Write-Host "$fail FAILED"; exit 1 } else { Write-Host 'ALL PASS' }
