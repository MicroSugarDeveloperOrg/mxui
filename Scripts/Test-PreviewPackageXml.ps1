#requires -Version 7.2
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'verification/preview-packages.ps1')
$root = Join-Path ([IO.Path]::GetTempPath()) ('mxui-xml-tests-' + [Guid]::NewGuid().ToString('N'))
$version = '0.0.0-fixture'
function Package([string]$Feed, [string]$Id, [System.Collections.IDictionary]$Documents) {
    New-Item -ItemType Directory -Path $Feed | Out-Null
    $archive = [IO.Compression.ZipFile]::Open((Join-Path $Feed "$Id.$version.nupkg"), 'Create')
    try {
        $Documents["$Id.nuspec"] = "<package><metadata><id>$Id</id><version>$version</version><authors>Test</authors><license>MIT</license><readme>README.md</readme></metadata></package>"
        $Documents['LICENSE'] = 'fixture'
        $Documents['README.md'] = 'fixture'
        foreach ($doc in $Documents.GetEnumerator()) {
            $writer = [IO.StreamWriter]::new($archive.CreateEntry($doc.Key).Open())
            try { $writer.Write([string]$doc.Value) } finally { $writer.Dispose() }
        }
    } finally { $archive.Dispose() }
}
function Rejects([string]$Name, [scriptblock]$Action, [string]$Expected) {
    try { & $Action | Out-Null }
    catch {
        if (!$_.Exception.Message.Contains($Expected) -or !$_.Exception.Message.Contains('.nupkg')) { throw }
        Write-Host "PASS $Name"
        return
    }
    throw "$Name did not reject as expected"
}
$docs = Join-Path $root 'documentation'
Package $docs 'Mxui.Docs' -Documents @{
    'lib/net10.0/Mxui.Docs.xml' = '<?xml version="1.0" encoding="utf-8"?><doc><summary>中文 &amp; UTF-8</summary></doc>'
    'ref/net10.0/Mxui.Docs.XML' = '<doc />'
}
$docsPath = (Get-ChildItem $docs -Filter '*.nupkg').FullName
$before = (Get-FileHash $docsPath).Hash
$null = Test-PreviewPackageSet $docs $version @('Mxui.Docs')
if ((Get-FileHash $docsPath).Hash -ne $before) { throw 'XML validation modified the archive.' }
Write-Host 'PASS UTF-8 documentation unchanged'
$brokenDocs = Join-Path $root 'broken-documentation'
Package $brokenDocs 'Mxui.Docs' -Documents ([ordered]@{
    'lib/net10.0/Mxui.Docs.xml' = '<doc />'
    'ref/net10.0/Mxui.Docs.XML' = '<doc><summary></doc>'
})
Rejects 'invalid second XML' { Test-PreviewPackageSet $brokenDocs $version @('Mxui.Docs') } 'ref/net10.0/Mxui.Docs.XML'
$emptyDocs = Join-Path $root 'empty-documentation'
Package $emptyDocs 'Mxui.Empty' -Documents @{ 'lib/net10.0/Mxui.Empty.xml' = '' }
Rejects 'empty XML' { Test-PreviewPackageSet $emptyDocs $version @() } 'lib/net10.0/Mxui.Empty.xml'
