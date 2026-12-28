param(
    [string]$Fxc = 'fxc',
    [string]$Glslc = 'glslc',
    [string]$SpirvVal = 'spirv-val',
    [switch]$SkipD3D11,
    [switch]$SkipVulkan
)
$ErrorActionPreference = 'Stop'
$root = [System.IO.Path]::GetFullPath($PSScriptRoot)

if (-not $SkipD3D11) {
    $fxcPath = (Get-Command $Fxc -ErrorAction Stop).Source
    $hlsl = Join-Path $root 'Scene3D.hlsl'
    $entries = @(
        @{ Entry = 'MeshVS';          Profile = 'vs_5_0'; Out = 'Scene3D.MeshVS.cso' },
        @{ Entry = 'MeshInstancedVS'; Profile = 'vs_5_0'; Out = 'Scene3D.MeshInstancedVS.cso' },
        @{ Entry = 'MeshPS';          Profile = 'ps_5_0'; Out = 'Scene3D.MeshPS.cso' },
        @{ Entry = 'LinePointVS';     Profile = 'vs_5_0'; Out = 'Scene3D.LinePointVS.cso' },
        @{ Entry = 'LinePointPS';     Profile = 'ps_5_0'; Out = 'Scene3D.LinePointPS.cso' }
    )
    foreach ($item in $entries) {
        $outFile = Join-Path $root $item.Out
        & $fxcPath /nologo /WX /O3 /T $item.Profile /E $item.Entry /Fo $outFile $hlsl
        if ($LASTEXITCODE -ne 0) { throw "fxc failed for $($item.Entry)" }
        $hash = (Get-FileHash -LiteralPath $outFile -Algorithm SHA256).Hash
        Write-Host "D3D11 OK: $($item.Out) SHA256=$hash"
    }
}

if (-not $SkipVulkan) {
    $glslcPath = (Get-Command $Glslc -ErrorAction Stop).Source
    $valPath = (Get-Command $SpirvVal -ErrorAction Stop).Source
    foreach ($stage in @('scene_mesh.vert', 'scene_mesh.frag', 'line_point.vert', 'line_point.frag')) {
        $src = Join-Path $root $stage
        $outFile = Join-Path $root ($stage + '.spv')
        & $glslcPath --target-env=vulkan1.0 -Werror $src -o $outFile
        if ($LASTEXITCODE -ne 0) { throw "glslc failed for $stage" }
        & $valPath --target-env vulkan1.0 $outFile
        if ($LASTEXITCODE -ne 0) { throw "spirv-val failed for $stage" }
        $hash = (Get-FileHash -LiteralPath $outFile -Algorithm SHA256).Hash
        Write-Host "Vulkan OK: $stage.spv SHA256=$hash"
    }
}
