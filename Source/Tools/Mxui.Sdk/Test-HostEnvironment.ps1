$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$project = Join-Path $repo 'Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj'
$results = @()
foreach ($hostOS in @('Windows', 'Linux', 'macOS')) {
    foreach ($platform in @('WinForms', 'WinUI', 'GTK3', 'GTK4', 'Android', 'iOS', 'macOS', 'Wasm', 'HarmonyOS')) {
        $arguments = @("-p:MxuiPlatform=$platform", "-p:MxuiHostOS=$hostOS", '-p:MxuiRenderMode=Software')
        $json = & dotnet msbuild $project -nologo @arguments -getProperty:MxuiHostOS,MxuiPlatform,MxuiCanRunOnCurrentHost,MxuiRunRequirements,DefineConstants,_RunDependsOn
        if ($LASTEXITCODE -ne 0) { throw "Could not evaluate $hostOS / $platform" }
        $properties = ($json -join "`n" | ConvertFrom-Json).Properties
        $expected = $platform -in @('GTK3','GTK4','Android','Wasm','HarmonyOS') -or
            ($platform -in @('WinForms','WinUI') -and $hostOS -eq 'Windows') -or
            ($platform -in @('iOS','macOS') -and $hostOS -eq 'macOS')
        if (($properties.MxuiCanRunOnCurrentHost -eq 'true') -ne $expected) { throw "Wrong run compatibility: $hostOS / $platform" }
        if (!$properties.MxuiRunRequirements) { throw 'Missing actionable dependencies' }
        if (!$properties.DefineConstants.Split(';').Contains('MXUI_' + $platform.ToUpperInvariant())) { throw 'Diagnostic host changed the target macro' }
        if ($platform -eq 'Android' -and $properties._RunDependsOn -notmatch 'Install;\s*_Run;') { throw 'Android lost its native deploy/run targets' }
        $validation = & dotnet msbuild $project -nologo @arguments -target:MxuiValidateRunHost -v:q 2>&1
        if ($expected -and $LASTEXITCODE -ne 0) { throw ($validation -join "`n") }
        if (!$expected -and ($LASTEXITCODE -eq 0 -or ($validation -join "`n") -notmatch 'MXUISDK011')) { throw 'Unsupported local run did not fail clearly' }
        $results += [pscustomobject]@{ Host=$hostOS; Target=$platform; LocalRunCompatible=$expected }
    }
}
$output = Join-Path $repo 'Binary/SingleProject/checks'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$results | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'host-run-compatibility.json')
Write-Output 'Passed 27 simulated host/target diagnostic checks; no application or cross-host device was launched.'
