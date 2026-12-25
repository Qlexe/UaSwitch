# Local Windows equivalent of fork/build.sh. No GitHub Actions account needed.
# Requires Git, .NET SDK 8+ and the .NET Framework 4.8 Developer Pack.
# All four test executables must pass before the portable archive is generated.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$src = Join-Path $root 'src'
$refs = if ($env:NET48_REFS) { $env:NET48_REFS } else {
    Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
}
$dotnet = (Get-Command dotnet -ErrorAction Stop).Source
$sdkRoot = Join-Path (Split-Path -Parent $dotnet) 'sdk'
$sdk = Get-ChildItem -LiteralPath $sdkRoot -Directory |
    Sort-Object { [version]($_.Name -replace '-.*$', '') } -Descending |
    Select-Object -First 1
if (-not $sdk) { throw 'Install the .NET SDK (8 or newer).' }
$csc = Join-Path $sdk.FullName 'Roslyn\bincore\csc.dll'
if (-not (Test-Path -LiteralPath $csc)) { throw "Compiler not found: $csc" }

$assemblies = @('mscorlib.dll','System.dll','System.Core.dll','System.Drawing.dll',
    'System.Windows.Forms.dll','Accessibility.dll','System.Web.Extensions.dll','System.Security.dll',
    'Facades\System.Runtime.dll','Facades\System.ValueTuple.dll')
$references = @()
foreach ($assembly in $assemblies) {
    $path = Join-Path $refs $assembly
    if (-not (Test-Path -LiteralPath $path)) {
        throw "Missing .NET Framework 4.8 Developer Pack reference: $path. Set NET48_REFS if necessary."
    }
    $references += "-r:$path"
}
$meta = Get-Content -Raw -LiteralPath (Join-Path $root 'fork\upstream.json') | ConvertFrom-Json
if ($meta.repository -ne 'uaswitch/UaSwitch' -or $meta.tag -notmatch '^v\d+\.\d+\.\d+$' -or $meta.commit -notmatch '^[0-9a-f]{40}$') {
    throw 'Invalid upstream metadata.'
}
& git -C $root merge-base --is-ancestor $meta.commit HEAD
if ($LASTEXITCODE -ne 0) { throw 'The upstream release must be an ancestor of HEAD. Use a full git clone.' }
$revision = [int](& git -C $root rev-list --count "$($meta.commit)..HEAD")
if ($LASTEXITCODE -ne 0 -or $revision -lt 1 -or $revision -gt 65534) { throw 'Invalid fork revision.' }
$version = $meta.tag.Substring(1) + '.' + $revision
foreach ($part in $version.Split('.')) {
    if ([int]$part -lt 0 -or [int]$part -gt 65534) { throw 'Version exceeds .NET constraints.' }
}

$temp = Join-Path ([System.IO.Path]::GetTempPath()) ("UaSwitchPlusBuild-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    # Stamp a temporary copy, keeping the source worktree unchanged even on failure.
    $assemblyPath = Join-Path $temp 'AssemblyInfo.cs'
    $assemblyText = [System.IO.File]::ReadAllText((Join-Path $src 'AssemblyInfo.cs'), [System.Text.Encoding]::UTF8)
    foreach ($attr in @('AssemblyVersion','AssemblyFileVersion','AssemblyInformationalVersion')) {
        $pattern = $attr + '\("[^"]+"\)'
        if ([regex]::Matches($assemblyText, $pattern).Count -ne 1) { throw "Missing or repeated $attr." }
        $assemblyText = [regex]::Replace($assemblyText, $pattern, ($attr + '("' + $version + '")'))
    }
    [System.IO.File]::WriteAllText($assemblyPath, $assemblyText, [System.Text.UTF8Encoding]::new($false))
    $commonSources = @(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File |
        Where-Object { $_.Name -notin @('Program.cs','AssemblyInfo.cs') } |
        Sort-Object Name | ForEach-Object FullName)
    $commonSources += @(Get-ChildItem -LiteralPath (Join-Path $src 'Custom') -Filter '*.cs' -File -Recurse |
        Sort-Object FullName | ForEach-Object FullName)
    $commonSources += $assemblyPath
    $resources = @()
    foreach ($dictionary in @('uk','en','ru','apo','g')) {
        $file = Join-Path $src "$dictionary.txt.gz"
        $resources += "-resource:$file,UaSwitch.$dictionary.txt.gz"
    }
    $common = @($csc,'-nologo','-noconfig','-nostdlib+','-langversion:latest','-nullable:enable','-optimize+','-platform:anycpu') + $references + $resources
    $exe = Join-Path $temp 'UaSwitch.exe'
    $appArgs = $common + @('-target:winexe', "-out:$exe",
        "-win32manifest:$(Join-Path $src 'app.manifest')", "-win32icon:$(Join-Path $src 'app.ico')",
        (Join-Path $src 'Program.cs')) + $commonSources
    & $dotnet @appArgs
    if ($LASTEXITCODE -ne 0) { throw "App compilation failed ($LASTEXITCODE)." }

    $tests = @('tests\autostart\AutostartTests.cs','tests\custom\UpdaterTests.cs',
        'tests\custom\EarlyLayoutTests.cs','tests\custom\AiRewriteTests.cs')
    foreach ($test in $tests) {
        $testExe = Join-Path $temp ([System.IO.Path]::GetFileNameWithoutExtension($test) + '.exe')
        $testArgs = $common + @('-target:exe', "-out:$testExe", (Join-Path $root $test)) + $commonSources
        & $dotnet @testArgs
        if ($LASTEXITCODE -ne 0) { throw "Test compilation failed: $test" }
        & $testExe
        if ($LASTEXITCODE -ne 0) { throw "Tests failed: $test" }
    }

    $package = Join-Path $temp 'package'
    New-Item -ItemType Directory -Path $package | Out-Null
    Copy-Item -LiteralPath $exe -Destination $package
    Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $package 'LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $src 'dist\THIRD-PARTY-NOTICES.txt') -Destination $package
    $readme = [System.IO.File]::ReadAllText((Join-Path $src 'dist\README.txt'), [System.Text.Encoding]::UTF8).Replace('{VER}', $version)
    [System.IO.File]::WriteAllText((Join-Path $package 'README.txt'), $readme, [System.Text.Encoding]::UTF8)
    "UaSwitch+ $version - fork Qlexe/UaSwitch. Original UaSwitch: Ruslan Pichkar (MIT). Close UaSwitch before replacing the previous executable." |
        Set-Content -LiteralPath (Join-Path $package 'FORK-README.txt') -Encoding ASCII
    $zipName = "UaSwitch-plus-$version-win.zip"
    $zip = Join-Path $temp $zipName
    Compress-Archive -Path (Join-Path $package '*') -DestinationPath $zip
    $out = Join-Path $root 'out'
    New-Item -ItemType Directory -Path $out -Force | Out-Null
    Copy-Item -LiteralPath $exe -Destination (Join-Path $out 'UaSwitch.exe') -Force
    Copy-Item -LiteralPath $zip -Destination (Join-Path $out $zipName) -Force
    $hashes = @(
        ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant() + "  $zipName")
        ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant() + '  UaSwitch.exe')
    )
    $hashes | Set-Content -LiteralPath (Join-Path $out "SHA256SUMS-$version.txt") -Encoding ASCII
    Write-Host "Ready: $(Join-Path $out $zipName)"
} finally {
    Remove-Item -LiteralPath $temp -Recurse -Force
}
