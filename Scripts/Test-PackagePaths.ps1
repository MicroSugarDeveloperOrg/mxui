#requires -Version 7.2
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/verification/package-paths.ps1"
$root = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid())
$null = New-Item -ItemType Directory $root
try {
    $index = 0
    foreach ($case in @(
        @('/home/', 'runner', '/', $false),
        @('/Users/', 'runneradmin', '/', $false),
        @('C:\Users\', 'vsts', '\', $false),
        @('/Users/', 'runneradmin2', '/', $true),
        @('/home/', 'not runner', '/', $true),
        @('D:\Users\', 'vsts.local', '\', $true))) {
        foreach ($encoding in [Text.Encoding]::UTF8, [Text.Encoding]::Unicode, [Text.Encoding]::BigEndianUnicode) {
            $file = Join-Path $root "test-$index.snupkg"
            $index++
            $outer = [IO.Compression.ZipFile]::Open($file, 'Create')
            try {
                $inner = [IO.Compression.ZipArchive]::new($outer.CreateEntry('inner.aar').Open(), 'Create')
                try {
                    $data = $inner.CreateEntry('lib/sub.pdb').Open()
                    try {
                        $data.Write([byte[]]::new(131069))
                        $data.Write($encoding.GetBytes(($case[0..2] -join '') + 'source'))
                    } finally { $data.Dispose() }
                } finally { $inner.Dispose() }
            } finally { $outer.Dispose() }
            $rejected = $false
            try { Assert-PackagePaths $file }
            catch {
                if ($_.Exception.Message -notlike '*inner.aar*sub.pdb*User directory*' -or
                    $_.Exception.Message.Contains($case[1])) { throw }
                $rejected = $true
            }
            if ($rejected -ne $case[3]) { throw "Unexpected path check for case $index." }
        }
    }
    Write-Host "PASS $index nested package path checks"
} finally { Remove-Item -LiteralPath $root -Recurse -Force }
