param([string] $Repository = (Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference = 'Stop'
$folder = Join-Path $Repository 'Binary/checks/wasm-startup'
New-Item -ItemType Directory -Force $folder | Out-Null
$cases = @(
    @{ Name = 'normal'; Html = '<!doctype html><html><head><script src="main.js"></script></head><body></body></html>'; Inject = $true },
    @{ Name = 'linked'; Html = '<html><HEAD data-app="gallery"><title>Gallery</title></HEAD><body></body></html>'; Inject = $true; Linked = $true },
    @{ Name = 'light'; Html = '<head><meta content="light" NAME="COLOR-SCHEME"></head>'; Inject = $false },
    @{ Name = 'dark'; Html = "<head><meta name='color-scheme' content='dark'></head>"; Inject = $false },
    @{ Name = 'unquoted'; Html = '<head><meta name=color-scheme content=light></head>'; Inject = $false },
    @{ Name = 'comments'; Html = '<!-- <head><meta name="color-scheme"> --><head><!-- <meta name="color-scheme"> --><script>const text = ''<meta name="color-scheme">'';</script></head>'; Inject = $true },
    @{ Name = 'existing'; Html = '<head><meta name="color-scheme" content="light dark"></head>'; Inject = $false },
    @{ Name = 'fixed'; Html = '<head><script src="main.js"></script></head>'; Inject = $true; Scheme = 'dark' },
    @{ Name = 'other'; Html = '<head><title>Not a startup document</title></head>'; Inject = $false; Other = $true }
)
$calls = ''; $items = ''; $hashes = @{}
foreach ($case in $cases) {
    $directory = Join-Path $folder $case.Name
    New-Item -ItemType Directory -Force (Join-Path $directory 'wwwroot') | Out-Null
    $inputFile = Join-Path $directory 'wwwroot/index.html'
    [IO.File]::WriteAllText($inputFile, $case.Html, [Text.UTF8Encoding]::new($false))
    $hashes[$inputFile] = (Get-FileHash $inputFile).Hash
    $link = if ($case.Other) { 'wwwroot/other.html' } else { 'wwwroot/index.html' }
    $items += "<Input_$($case.Name) Include=`"$inputFile`" Link=`"$link`" CopyToOutputDirectory=`"PreserveNewest`" />"
    $output = Join-Path $directory 'generated'
    # Running twice also exercises idempotent output generation in one build.
    $scheme = if ($case.Scheme) { $case.Scheme } else { 'light dark' }
    $calls += "<MxuiPrepareWasmStartup Sources=`"@(Input_$($case.Name))`" OutputDirectory=`"$output`" ColorScheme=`"$scheme`" /><MxuiPrepareWasmStartup Sources=`"@(Input_$($case.Name))`" OutputDirectory=`"$output`" ColorScheme=`"$scheme`" />"
}
$targets = Join-Path $Repository 'Build/Mxui.Wasm.Startup.targets'
$project = Join-Path $folder 'startup.proj'
[IO.File]::WriteAllText($project, "<Project><Import Project=`"$targets`" /><ItemGroup>$items</ItemGroup><Target Name=`"Test`">$calls</Target></Project>")
& dotnet msbuild $project -t:Test -nologo -m:1 -nodeReuse:false
if ($LASTEXITCODE -ne 0) { throw 'Startup task compilation/execution failed.' }
foreach ($case in $cases) {
    $directory = Join-Path $folder $case.Name
    $inputFile = Join-Path $directory 'wwwroot/index.html'
    if ((Get-FileHash $inputFile).Hash -ne $hashes[$inputFile]) { throw "$($case.Name): source was mutated." }
    $output = Join-Path $directory 'generated/wwwroot/index.html'
    if ($case.Inject) {
        $html = [IO.File]::ReadAllText($output)
        $scheme = if ($case.Scheme) { $case.Scheme } else { 'light dark' }
        $marker = "<meta name=`"color-scheme`" content=`"$scheme`">"
        if ([regex]::Matches($html, [regex]::Escape($marker)).Count -ne 1) { throw "$($case.Name): expected exactly one declaration." }
        if ($html.Contains('<script') -and $html.IndexOf($marker) -gt $html.IndexOf('<script')) { throw "$($case.Name): declaration is too late." }
        $stamp = (Get-Item $output).LastWriteTimeUtc
        $case.Stamp = $stamp
    } elseif (Test-Path $output) { throw "$($case.Name): explicit policy or unrelated asset was replaced." }
}
& dotnet msbuild $project -t:Test -nologo -m:1 -nodeReuse:false
if ($LASTEXITCODE -ne 0) { throw 'Repeat startup build failed.' }
foreach ($case in $cases | Where-Object Inject) {
    $output = Join-Path $folder "$($case.Name)/generated/wwwroot/index.html"
    if ((Get-Item $output).LastWriteTimeUtc -ne $case.Stamp) { throw "$($case.Name): unchanged output was rewritten." }
}
Write-Host 'PASS: 9 startup HTML cases; source preservation, explicit policy, fixed scheme, early declaration and incremental writes.'
