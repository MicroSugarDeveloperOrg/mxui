#requires -Version 7.2
# Compile real positive/negative packages. Never load the fixture assembly.
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ('mxui-api-' + [guid]::NewGuid())
$check = Join-Path $PSScriptRoot 'check-public-api.ps1'
$null = New-Item -ItemType Directory $root
try {
    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable></PropertyGroup></Project>' |
        Set-Content "$root/Fixture.csproj"
    $body = @'
using System.ComponentModel;
public class Contract {
    [EditorBrowsable(EditorBrowsableState.Never)]
    protected string? Read(string? key = "A") => key;
    public int Existing { get; protected set; }
    private int Hidden() => 0;
}
'@
    function Pack([string]$text) {
        Set-Content "$root/Contract.cs" $text
        & dotnet pack "$root/Fixture.csproj" -c Release -o "$root/feed" -p:NuGetAudit=false --nologo -v:q
        if ($LASTEXITCODE) { throw 'Fixture pack failed.' }
    }
    $options = @{ Packages = "$root/feed"; Baseline = "$root/api" }
    Pack $body
    & $check @options -Mode write
    $lines = Get-Content "$root/api/Fixture.txt" -Raw
    if (!$lines.Contains('[EditorBrowsable(Never)] protected string?') -or !$lines.Contains('key = "A"') -or
        !$lines.Contains('protected set;') -or $lines.Contains('Hidden')) { throw "Incomplete inventory: $lines" }
    Pack ($body.Replace('Hidden','InternalDetail'))
    & $check @options
    foreach ($case in ([ordered]@{
        removal = $body.Replace('public int Existing','private int Existing').Replace('protected set;', 'set;')
        addition = $body.Replace('private int Hidden', 'public int Added')
        default = $body.Replace('"A"', '"B"')
        nullable = $body.Replace('string? Read', 'string Read').Replace('=> key;', '=> key!;')
        browsing = $body.Replace('EditorBrowsableState.Never', 'EditorBrowsableState.Always')
    }).GetEnumerator()) {
        Pack $case.Value
        try {
            & $check @options
            throw "Unexpected pass: $($case.Key)"
        } catch {
            if ($_.Exception.Message -notlike 'API inventory mismatch*' -or $LASTEXITCODE -ne 3) { throw }
            Write-Host "Rejected $($case.Key)"
        }
    }
} finally { Remove-Item -LiteralPath $root -Recurse -Force }
