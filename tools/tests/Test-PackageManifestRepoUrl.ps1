# Plain assertions (no Pester) for the RepoUrl the packager stamps into the SHIPPED manifest in
# tools/Package-Plugin.ps1 (2026-12-29, follow-up to issue #44 on LazyFateAutomation).
# Dalamud links an installed plugin to its feed entry by InternalName AND RepoUrl: the remote
# manifest for an Installed Plugins row is the first available manifest with
#   rm.InternalName == plugin.Manifest.InternalName && rm.RepoUrl == plugin.Manifest.RepoUrl
# and that row's "Receive plugin testing versions" item is disabled while none is found
# (ImRaii.Disabled(remoteManifest == null)). Dalamud never writes RepoUrl into an installed
# manifest itself, so whatever the zip carries is what the installer compares for the life of
# the install. Before this fix every zip this repo shipped failed the comparison: most
# manifests carried no RepoUrl at all, and the few that did carried the repo-root URL while
# pluginmaster.json carries .../tree/main/src/<Plugin>. The All Plugins tab pairs by
# InternalName alone, which is why the opt-in worked there and nowhere else.
# Runs the REAL packager against a scratch git repo (stubbed dotnet, bare local origin,
# -NoRelease), so the stamping is exercised end-to-end: no build, no network, no writes
# outside the scratch dirs. Asserted on BOTH shipped copies - plugins/<P>/testing/<P>.json and
# the manifest inside testing.zip - plus the pluginmaster.json entry it must agree with.
# Run: powershell -NoProfile -File tools/tests/Test-PackageManifestRepoUrl.ps1  (no pwsh on DAJOEYROG)
$ErrorActionPreference = 'Stop'

$repoTools = Split-Path $PSScriptRoot -Parent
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

$masterRepoUrl    = 'https://example.invalid/feeds/GuardProbe'                     # what pluginmaster.json says
$canonicalRepoUrl = 'https://github.com/dajoey/lalalazy/tree/main/src/GuardProbe'   # the packager's default for a new plugin

# Scratch layout, rebuilt per case so git state never leaks between cases (the shape of
# Test-PackagePredirtSeal.ps1):
#   <scratch>\                      the worktree (main, one initial commit, bare origin)
#   <scratch>-origin.git\           bare remote the packager can really push to (sibling)
#   <scratch>\stub\built-manifest.json   the manifest the stubbed dotnet "builds"
#   <scratch>\stub\dotnet.cmd       fake dotnet: copies that manifest + a dll into bin\Release
# $MasterRepoUrl: RepoUrl of the GuardProbe entry in pluginmaster.json; $null = no entry at all
# (the brand-new plugin shape). $BuiltRepoUrl: RepoUrl the built manifest carries; $null = none.
$scratchList = @()
function New-ScratchRepo([string]$MasterRepoUrl, [string]$BuiltRepoUrl) {
    $scratch = Join-Path ([IO.Path]::GetTempPath()) ("lala-repourl-test-" + [IO.Path]::GetRandomFileName())
    $script:scratchList += $scratch
    $root = Join-Path $scratch 'src\GuardProbe'
    New-Item -ItemType Directory -Force -Path (Join-Path $scratch 'tools\tests'), $root, (Join-Path $scratch 'stub') | Out-Null
    Copy-Item $realScript (Join-Path $scratch 'tools\Package-Plugin.ps1')
    Copy-Item $realLinks (Join-Path $scratch 'tools\PackageLinks.ps1')
    Copy-Item $realGate (Join-Path $scratch 'tools\check-dalamud-manifest.py')
    # tools/, stub/ and build output are ignored: only release-owned paths may ever be dirty.
    [IO.File]::WriteAllText((Join-Path $scratch '.gitignore'), ".vs/`nbin/`nobj/`nlib/`nstub/`ntools/`n", [Text.UTF8Encoding]::new($false))
    $utf8 = [Text.UTF8Encoding]::new($false)

    # Every field the packager assigns on an existing entry must be present (a PSCustomObject
    # from ConvertFrom-Json refuses plain assignment to a property it does not have).
    $other = '{"InternalName":"OtherPlugin","AssemblyVersion":"0.0.1.0","Author":"t","Name":"OtherPlugin","Punchline":"p","Description":"d","DalamudApiLevel":10,"Tags":[],"CategoryTags":[],"IconUrl":"","DownloadLinkInstall":"","DownloadLinkUpdate":"","DownloadLinkTesting":"","RepoUrl":"https://example.invalid/feeds/OtherPlugin"}'
    $probe = $null
    if ($MasterRepoUrl) {
        $probe = '{"InternalName":"GuardProbe","AssemblyVersion":"0.0.1.0","Author":"t","Name":"GuardProbe","Punchline":"p","Description":"d","DalamudApiLevel":10,"Tags":[],"CategoryTags":[],"IconUrl":"","DownloadLinkInstall":"","DownloadLinkUpdate":"","DownloadLinkTesting":"","RepoUrl":"' + $MasterRepoUrl + '"}'
    }
    $master = if ($probe) { "[$other,$probe]" } else { "[$other]" }
    [IO.File]::WriteAllText((Join-Path $scratch 'pluginmaster.json'), $master, $utf8)
    [IO.File]::WriteAllText((Join-Path $scratch 'README.md'), "# scratch`n", $utf8)
    # A tracked file under plugins/ keeps git from collapsing the whole untracked plugins/ tree.
    New-Item -ItemType Directory -Force -Path (Join-Path $scratch 'plugins\OtherPlugin\latest') | Out-Null
    [IO.File]::WriteAllText((Join-Path $scratch 'plugins\OtherPlugin\latest\OtherPlugin.json'), '{"AssemblyVersion":"0.0.1.0"}', $utf8)
    [IO.File]::WriteAllText((Join-Path $root 'GuardProbe.csproj'), @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <Version>0.0.1.0</Version>
  </PropertyGroup>
</Project>
"@, $utf8)

    # The built manifest: no RepoUrl unless the case says so (the pre-fix shape).
    $built = '{"InternalName":"GuardProbe","AssemblyVersion":"0.0.2.0","Author":"Test Author","Name":"GuardProbe","Punchline":"probe","Description":"probe","DalamudApiLevel":10'
    if ($BuiltRepoUrl) { $built += ',"RepoUrl":"' + $BuiltRepoUrl + '"' }
    $built += '}'
    [IO.File]::WriteAllText((Join-Path $scratch 'stub\built-manifest.json'), $built, $utf8)

    # dotnet stub: hands the packager its built manifest + dll, builds nothing.
    $stubPs1 = Join-Path $scratch 'stub\dotnet-build.ps1'
    [IO.File]::WriteAllText($stubPs1, @"
`$out = Join-Path '$root' 'bin\Release'
New-Item -ItemType Directory -Force -Path `$out | Out-Null
Copy-Item (Join-Path '$scratch' 'stub\built-manifest.json') (Join-Path `$out 'GuardProbe.json') -Force
Set-Content -Path (Join-Path `$out 'GuardProbe.dll') -Value 'stub dll'
"@)
    [IO.File]::WriteAllText((Join-Path $scratch 'stub\dotnet.cmd'), "@echo off`r`npowershell -NoProfile -ExecutionPolicy Bypass -File `"$stubPs1`"`r`nexit /b %ERRORLEVEL%`r`n")
    # Prepended, so `dotnet build` inside the packager resolves to the stub, not the real SDK.
    $env:Path = "$(Join-Path $scratch 'stub');$env:Path"

    git -C $scratch init | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "scratch git init failed" }
    git -C $scratch config user.name 'RepoUrl Stamp Test'
    git -C $scratch config user.email 'repourl-stamp-test@example.invalid'
    git -C $scratch config core.autocrlf false
    git -C $scratch add -- .gitignore pluginmaster.json README.md src/GuardProbe/GuardProbe.csproj plugins/OtherPlugin/latest/OtherPlugin.json
    if ($LASTEXITCODE -ne 0) { throw "scratch git add failed" }
    git -C $scratch commit -q -m 'initial'
    if ($LASTEXITCODE -ne 0) { throw "scratch git commit failed" }
    git -C $scratch branch -M main
    $origin = "$scratch-origin.git"   # SIBLING of the worktree - inside it, it would be foreign dirt
    git init --bare --quiet $origin
    if ($LASTEXITCODE -ne 0) { throw "scratch bare origin failed" }
    git -C $scratch remote add origin $origin
    git -C $scratch push --quiet origin main
    if ($LASTEXITCODE -ne 0) { throw "scratch initial push failed" }

    # The release edit under test: version bumped in the worktree, uncommitted (the release
    # commit sweeps it), while pluginmaster still registers 0.0.1.0.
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
    # An absent seal file is tolerated; the nightly gates' pre-dirt seal is not under test here.
    $env:LALA_PREDIRT_SEAL = "$Scratch-no-such-run-state\pre-dirty.txt"
    $script:caught = $null
    try { & (Join-Path $Scratch 'tools\Package-Plugin.ps1') -PluginName GuardProbe -Channel testing -NoRelease } catch { $script:caught = $_ }
}

# Both shipped copies of the manifest: the standalone plugins/<P>/testing/<P>.json and the one
# zipped into testing.zip (the bytes a player's Dalamud installs and then compares).
function Read-ShippedManifests([string]$Scratch) {
    $dir = Join-Path $Scratch 'plugins\GuardProbe\testing'
    $standalonePath = Join-Path $dir 'GuardProbe.json'
    $zipPath = Join-Path $dir 'testing.zip'
    CheckTrue 'shipped standalone manifest exists' (Test-Path $standalonePath)
    CheckTrue 'shipped testing.zip exists'          (Test-Path $zipPath)
    if (-not ((Test-Path $standalonePath) -and (Test-Path $zipPath))) { return @{ Standalone = $null; InZip = $null } }
    $standalone = [IO.File]::ReadAllText($standalonePath, [Text.Encoding]::UTF8) | ConvertFrom-Json
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        $entry = $zip.Entries | Where-Object { $_.Name -eq 'GuardProbe.json' } | Select-Object -First 1
        if (-not $entry) { throw 'GuardProbe.json not found inside testing.zip' }
        $reader = New-Object IO.StreamReader($entry.Open(), [Text.Encoding]::UTF8)
        try { $inZip = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
    } finally { $zip.Dispose() }
    return @{ Standalone = $standalone; InZip = $inZip }
}

function Get-MasterRepoUrl([string]$Scratch) {
    $list = [IO.File]::ReadAllText((Join-Path $Scratch 'pluginmaster.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json
    $e = $list | Where-Object { $_.InternalName -eq 'GuardProbe' }
    if ($e) { return [string]$e.RepoUrl } else { return '<no entry>' }
}

Write-Host '=== Case A: built manifest has NO RepoUrl, pluginmaster.json carries one (the issue #44 shape) ==='
$s = New-ScratchRepo -MasterRepoUrl $masterRepoUrl -BuiltRepoUrl $null
Invoke-Packager -Scratch $s
CheckTrue 'A: run completed without refusal' ($null -eq $script:caught)
if ($script:caught) { Write-Host "  error: $($script:caught.Exception.Message)" }
$m = Read-ShippedManifests $s
Check 'A: standalone manifest RepoUrl == pluginmaster.json' "$(if ($m.Standalone) { $m.Standalone.RepoUrl })" $masterRepoUrl
Check 'A: in-zip manifest RepoUrl == pluginmaster.json'      "$(if ($m.InZip) { $m.InZip.RepoUrl })"      $masterRepoUrl
Check 'A: pluginmaster.json RepoUrl left as it was'          (Get-MasterRepoUrl $s) $masterRepoUrl

Write-Host '=== Case B: built manifest carries a DIFFERENT RepoUrl (the repo-root URL shape) ==='
$s = New-ScratchRepo -MasterRepoUrl $masterRepoUrl -BuiltRepoUrl 'https://example.invalid/stale/root-url'
Invoke-Packager -Scratch $s
CheckTrue 'B: run completed without refusal' ($null -eq $script:caught)
if ($script:caught) { Write-Host "  error: $($script:caught.Exception.Message)" }
$m = Read-ShippedManifests $s
Check 'B: standalone manifest RepoUrl == pluginmaster.json' "$(if ($m.Standalone) { $m.Standalone.RepoUrl })" $masterRepoUrl
Check 'B: in-zip manifest RepoUrl == pluginmaster.json'      "$(if ($m.InZip) { $m.InZip.RepoUrl })"      $masterRepoUrl

Write-Host '=== Case C: brand-new plugin (no pluginmaster entry) - the default in the zip AND the new entry ==='
$s = New-ScratchRepo -MasterRepoUrl $null -BuiltRepoUrl $null
Invoke-Packager -Scratch $s
CheckTrue 'C: run completed without refusal' ($null -eq $script:caught)
if ($script:caught) { Write-Host "  error: $($script:caught.Exception.Message)" }
$m = Read-ShippedManifests $s
Check 'C: standalone manifest RepoUrl == canonical default' "$(if ($m.Standalone) { $m.Standalone.RepoUrl })" $canonicalRepoUrl
Check 'C: in-zip manifest RepoUrl == canonical default'      "$(if ($m.InZip) { $m.InZip.RepoUrl })"      $canonicalRepoUrl
Check 'C: new pluginmaster entry carries the SAME RepoUrl'   (Get-MasterRepoUrl $s) $canonicalRepoUrl

Remove-Item Env:\LALA_PREDIRT_SEAL -ErrorAction SilentlyContinue
foreach ($s in $scratchList) {
    Remove-Item -Recurse -Force @($s, "$s-origin.git", "$s-no-such-run-state") -ErrorAction SilentlyContinue
}
if ($fail) { Write-Host "$fail FAILED"; exit 1 } else { Write-Host 'ALL PASS' }
