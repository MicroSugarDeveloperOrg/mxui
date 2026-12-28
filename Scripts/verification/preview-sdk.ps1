# SDK selection for preview packaging and validation. Release manifests name a minimum
# stable SDK and a global.json rollForward policy. Every host uses the newest matching
# SDK it has installed; one run then pins that exact version and records it.
function Test-PreviewSdk([string]$Sdk, [string]$Minimum, [string]$RollForward) {
    if ($Sdk -notmatch '^\d+\.\d+\.\d+$' -or $Minimum -notmatch '^\d+\.\d+\.\d+$') { return $false }
    # Manifests released before the policy existed pinned one exact SDK.
    if (!$RollForward -or $RollForward -eq 'disable') { return $Sdk -eq $Minimum }
    if ($RollForward -ne 'latestFeature') { throw "Unsupported SDK rollForward policy: $RollForward" }
    $actual = [version]$Sdk; $required = [version]$Minimum
    return $actual.Major -eq $required.Major -and $actual.Minor -eq $required.Minor -and $actual -ge $required
}

function Resolve-PreviewSdk([string]$Minimum, [string]$RollForward) {
    if (!$RollForward) { $RollForward = 'disable' }
    $probe = Join-Path ([IO.Path]::GetTempPath()) ('mxui-preview-sdk-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $probe | Out-Null
    try {
        @{sdk=@{version=$Minimum;allowPrerelease=$false;rollForward=$RollForward}} | ConvertTo-Json |
            Set-Content -LiteralPath (Join-Path $probe 'global.json') -Encoding utf8
        Push-Location $probe
        try { $output = (& dotnet --version 2>&1 | Out-String).Trim(); $code = $LASTEXITCODE } finally { Pop-Location }
    } finally { Remove-Item -LiteralPath $probe -Recurse -Force }
    if ($code -ne 0 -or !(Test-PreviewSdk $output $Minimum $RollForward)) {
        throw "No installed stable .NET SDK satisfies $Minimum with rollForward $RollForward. dotnet reported: $output"
    }
    return $output
}

# Apple workloads name the Xcode they need, so it follows the installed workload.
function Get-PreviewRequiredXcode([string]$Profile, [string]$Framework, [string]$PacksDirectory) {
    $props = @(Get-ChildItem -Path (Join-Path $PacksDirectory "Microsoft.$Profile.Sdk.${Framework}_*/*/targets/Microsoft.$Profile.Sdk.Versions.props") -File |
        Sort-Object { [version]($_.Directory.Parent.Name -replace '-.*$') } -Descending)
    if (!$props.Count) { throw "The $Profile workload for $Framework is not installed in $PacksDirectory." }
    $xcode = [regex]::Match((Get-Content -LiteralPath $props[0].FullName -Raw), '<_?RecommendedXcodeVersion>(\d+(?:\.\d+)+)<')
    if (!$xcode.Success) { throw "The $Profile workload does not name its Xcode version: $($props[0].FullName)" }
    return $xcode.Groups[1].Value
}
