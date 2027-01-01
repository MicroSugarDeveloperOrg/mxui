#requires -Version 7.2
# Compile real positive/negative packages. Never load the fixture assembly.
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ('mxui-api-' + [guid]::NewGuid())
$check = Join-Path $PSScriptRoot 'check-public-api.ps1'
$null = New-Item -ItemType Directory $root
try {
    # Put the dependency later in the feed to verify that file order does not matter.
    $null = New-Item -ItemType Directory "$root/obj/types"
    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>' |
        Set-Content "$root/obj/types/Types.csproj"
    '[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Fixture")] namespace Shared; public enum PopupPlacement { Bottom } public struct Point { } public struct Pair<T> { } public class Label { } public interface IPublicContract { } internal interface IInternalCrossPackage { }' | Set-Content "$root/obj/types/Types.cs"
    dotnet pack "$root/obj/types/Types.csproj" -c Release -o "$root/feed" -p:NuGetAudit=false --nologo -v:q
    if ($LASTEXITCODE) { throw 'Dependency pack failed.' }
    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable></PropertyGroup><ItemGroup><ProjectReference Include="obj/types/Types.csproj" /></ItemGroup></Project>' |
        Set-Content "$root/Fixture.csproj"
    $body = @'
using System.ComponentModel;
public class Menu {
    public Shared.Label? Label { get; }
    public Shared.Label? Title { get; }
    public Shared.Label? Description { get; }
    public virtual Shared.PopupPlacement DefaultOpenPlacement => default;
    public virtual Shared.Point? PlacementAnchor => null;
}
internal interface IInternalSameAssembly { }
public class Contract : Shared.IPublicContract, Shared.IInternalCrossPackage, IInternalSameAssembly {
    private interface IPrivateNested { }
    public class Nested : IPrivateNested { }
    public Shared.Label Combine(Shared.Pair<int> pair, string suffix = "Point!") => new();
    public Shared.Label Drag(Shared.Point point) => new();
    public Shared.PopupPlacement Placement { get; }
    public Shared.PopupPlacement? OptionalPlacement { get; }
    public Shared.Label? OptionalLabel { get; }
    public Shared.Point? Optional { get; }
    public Shared.Point Move(Shared.Point value) => value;
    public Shared.Label Echo(Shared.Label label) => label;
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
    if (!$lines.Contains('Shared.Pair<int> pair') -or !$lines.Contains('suffix = "Point!"') -or
        !$lines.Contains('Shared.Label! Contract.Drag(Shared.Point point)') -or
        !$lines.Contains('Shared.PopupPlacement Menu.DefaultOpenPlacement') -or
        !$lines.Contains('Shared.Point? Menu.PlacementAnchor') -or
        !$lines.Contains('Shared.Label? Menu.Title') -or
        !$lines.Contains('Shared.PopupPlacement Contract.Placement') -or
        !$lines.Contains('Shared.PopupPlacement? Contract.OptionalPlacement') -or
        !$lines.Contains('Shared.Label? Contract.OptionalLabel') -or
        !$lines.Contains('Shared.Point? Contract.Optional') -or
        !$lines.Contains('Shared.Point Contract.Move(Shared.Point value)') -or
        !$lines.Contains('Shared.Label! Contract.Echo(Shared.Label! label)')) { throw "Incorrect cross-package types: $lines" }
    if (!$lines.Contains('[EditorBrowsable(Never)] protected string?') -or !$lines.Contains('key = "A"') -or
        !$lines.Contains('protected set;') -or $lines.Contains('Hidden')) { throw "Incomplete inventory: $lines" }
    if (!$lines.Contains('implements Shared.IPublicContract') -or
        $lines.Contains('IInternalCrossPackage') -or $lines.Contains('IInternalSameAssembly') -or
        $lines.Contains('IPrivateNested')) { throw "Non-public interface handling failed: $lines" }
    Pack ($body.Replace('Hidden','InternalDetail').Replace(', Shared.IInternalCrossPackage, IInternalSameAssembly', ''))
    & $check @options
    foreach ($case in ([ordered]@{
        removal = $body.Replace('public int Existing','private int Existing').Replace('protected set;', 'set;')
        addition = $body.Replace('private int Hidden', 'public int Added')
        default = $body.Replace('"A"', '"B"')
        nullable = $body.Replace('string? Read', 'string Read').Replace('=> key;', '=> key!;')
        browsing = $body.Replace('EditorBrowsableState.Never', 'EditorBrowsableState.Always')
        interfaceRemoval = $body.Replace('Shared.IPublicContract, ', '')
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
