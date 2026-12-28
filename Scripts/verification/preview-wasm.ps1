#requires -Version 7.2
# Publish checks for the .NET 10 and .NET 11 boot resources.
function Test-PreviewWasmPublish([string]$PublishDirectory, [ValidateSet('Software','NativeGpu','SkiaGpu')][string]$Mode) {
    $webRoot=[IO.Path]::GetFullPath((Join-Path $PublishDirectory 'wwwroot'))
    function Required([string]$Relative) {
        $path=[IO.Path]::GetFullPath((Join-Path $webRoot $Relative))
        [void](Get-PreviewRelativePath $webRoot $path)
        if(!(Test-Path -LiteralPath $path -PathType Leaf)){throw "Missing Wasm publish asset: $Relative"}
        return $path
    }
    $html=[IO.File]::ReadAllText((Required 'index.html'))
    if($html -notmatch 'color-scheme' -or $html -notmatch 'mxui-startup-screen'){throw 'Missing framework startup color/loading screen.'}
    [void](Required 'main.js');[void](Required 'Mxui.Wasm/mxui.js');[void](Required 'Mxui.Wasm.Render/render.js')
    if($Mode -eq 'Software'){[void](Required 'Mxui.Wasm.Render/drawing.js')}
    if($Mode -eq 'NativeGpu'){[void](Required 'Mxui.Wasm.Render.WebGL2/gpu2d.js')}
    if($Mode -eq 'SkiaGpu'){
        [void](Required 'Mxui.Wasm.Render.Skia/canvaskit/canvaskit.js')
        [void](Required 'Mxui.Wasm.Render.Skia/canvaskit/canvaskit.wasm')
        [void](Required 'Mxui.Wasm.Render.Skia/canvaskit/LICENSE')
    }
    $loader=[IO.File]::ReadAllText((Required '_framework/dotnet.js'))
    $match=[regex]::Match($loader,'/\*json-start\*/(?<config>.*?)/\*json-end\*/',[Text.RegularExpressions.RegexOptions]::Singleline)
    if(!$match.Success){throw 'Missing embedded .NET boot configuration.'}
    $boot=$match.Groups['config'].Value | ConvertFrom-Json -AsHashtable
    if(!$boot.mainAssemblyName -or (!$boot.resources.assembly -and !$boot.resources.coreAssembly) -or !$boot.resources.wasmNative){throw 'Incomplete Wasm boot configuration.'}
    if($boot.runtimeConfig.runtimeOptions.configProperties['System.Reflection.Metadata.MetadataUpdater.IsSupported'] -eq $true){throw 'Release boot configuration enables MetadataUpdater.'}
    $resources=[Collections.Generic.List[object]]::new()
    function Collect($Value) {
        if($Value -is [Collections.IDictionary]){
            if($Value.Contains('name')){ $resources.Add($Value) }
            else {foreach($child in $Value.Values){Collect $child}}
        }elseif($Value -is [Array]){foreach($child in $Value){Collect $child}}
    }
    Collect $boot.resources
    $managed=@($resources | Where-Object { $_.virtualPath -match '\.(dll|wasm)$' } | ForEach-Object { [IO.Path]::GetFileNameWithoutExtension($_.virtualPath) })
    foreach($name in $managed){
        if($name -match '^(Mxui\.HotReload|Mxui\.Drawing\.Css\.Compiler|Mxui\.Wasm\.Launcher|Microsoft\.CodeAnalysis($|\.)|Microsoft\.DotNet\.HotReload($|\.))'){throw "Development tooling leaked into Wasm Release: $name"}
    }
    if('Mxui.Wasm.Render' -notin $managed){throw 'Missing managed Wasm render bridge.'}
    $selected=@{Software='';NativeGpu='Mxui.Wasm.Render.WebGL2';SkiaGpu='Mxui.Wasm.Render.Skia'}[$Mode]
    foreach($renderer in @('Mxui.Wasm.Render.WebGL2','Mxui.Wasm.Render.Skia','Mxui.Wasm.Render.Dom')){
        if(($renderer -eq $selected) -ne ($renderer -in $managed)){throw "Wrong Wasm renderer closure: $Mode / $renderer"}
    }
    $seen=@{};$checked=0;$compressed=0
    foreach($asset in $resources){
        $name=[string]$asset.name
        if(!$name -or $name -match '^[a-zA-Z][a-zA-Z0-9+.-]*:|^[\\/]'){throw "Unexpected external/absolute boot resource: $name"}
        $relative=if($name.StartsWith('_content/')){$name}else{'_framework/'+$name}
        $path=Required $relative
        if($seen.ContainsKey($path)){continue};$seen[$path]=$true
        $integrity=if($asset.hash){$asset.hash}else{$asset.integrity}
        if(!$integrity){continue}
        if($integrity -notmatch '^sha256-([A-Za-z0-9+/]{43}=)$'){throw "Unsupported boot integrity: $name"}
        $expected=$Matches[1]
        foreach($extension in @('','.gz','.br')){
            $file=$path+$extension;if(!(Test-Path -LiteralPath $file)){continue}
            $inputStream=[IO.File]::OpenRead($file);$decoded=$inputStream;$sha=[Security.Cryptography.SHA256]::Create()
            try{
                if($extension -eq '.gz'){$decoded=[IO.Compression.GZipStream]::new($inputStream,[IO.Compression.CompressionMode]::Decompress)}
                if($extension -eq '.br'){$decoded=[IO.Compression.BrotliStream]::new($inputStream,[IO.Compression.CompressionMode]::Decompress)}
                $actual=[Convert]::ToBase64String($sha.ComputeHash($decoded))
                if($actual -ne $expected){throw "Wasm integrity mismatch: $relative$extension"}
            }finally{if($decoded -ne $inputStream){$decoded.Dispose()};$inputStream.Dispose();$sha.Dispose()}
            if($extension){$compressed++}else{$checked++}
        }
    }
    if(!$checked){throw 'No hashed Wasm resources were validated.'}
    return @{mode=$Mode;bootResources=$seen.Count;integrityResources=$checked;compressedVariants=$compressed;startupHtml=$true;rendererClosure=$true;developmentToolingExcluded=$true;aot=$false}
}
