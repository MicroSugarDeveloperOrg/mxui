[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Destination,
    [Parameter(Mandatory)] [string] $MxuiRoot,
    [ValidatePattern('^[A-Za-z0-9-]+$')] [string[]] $Platforms = @('GTK3-ARM64-Software', 'GTK4-ARM64-Software', 'WinUI-x64-Software')
)
$ErrorActionPreference = 'Stop'
$source = [Security.SecurityElement]::Escape([IO.Path]::GetFullPath($MxuiRoot).Replace('\', '/'))
$destinationPath = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath (Join-Path $destinationPath 'ReferencePlatforms.slnx')) {
    throw "The fixture already exists in $destinationPath."
}
foreach ($name in 'App', 'Feature', 'Shared') {
    [void][IO.Directory]::CreateDirectory((Join-Path $destinationPath $name))
}
@"
<Project>
  <PropertyGroup>
    <MxuiSourceRoot>$source</MxuiSourceRoot>
    <MxuiEnableDefaultReferences>false</MxuiEnableDefaultReferences>
  </PropertyGroup>
  <Import Project="`$(MxuiSourceRoot)/Source/Tools/Mxui.Sdk/Sdk/Sdk.props" />
  <PropertyGroup>
    <TargetFramework>`$(_MxuiExpectedFramework)</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../Feature/Feature.csproj" />
  </ItemGroup>
  <Import Project="`$(MxuiSourceRoot)/Source/Tools/Mxui.Sdk/Sdk/Sdk.targets" />
</Project>
"@ | Set-Content (Join-Path $destinationPath 'App/App.csproj')
'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include="../Shared/Shared.csproj" /></ItemGroup></Project>' | Set-Content (Join-Path $destinationPath 'Feature/Feature.csproj')
'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>' | Set-Content (Join-Path $destinationPath 'Shared/Shared.csproj')
'System.Console.WriteLine(Fixture.Feature.Value);' | Set-Content (Join-Path $destinationPath 'App/Program.cs')
'namespace Fixture; public static class Feature { public static int Value => Shared.Value; }' | Set-Content (Join-Path $destinationPath 'Feature/Feature.cs')
'namespace Fixture; public static class Shared { public const int Value = 42; }' | Set-Content (Join-Path $destinationPath 'Shared/Shared.cs')
$configurations = ($Platforms | ForEach-Object { "    <Platform Name=`"$_`" />" }) -join "`n"
$appMapping = ($Platforms | ForEach-Object { "    <Platform Solution=`"*|$_`" Project=`"$_`" />" }) -join "`n"
$libraryMapping = ($Platforms | ForEach-Object { "    <Platform Solution=`"*|$_`" Project=`"Any CPU`" />" }) -join "`n"
@"
<Solution>
  <Configurations>
$configurations
  </Configurations>
  <Project Path="App/App.csproj">
$appMapping
  </Project>
  <Project Path="Feature/Feature.csproj">
$libraryMapping
  </Project>
  <Project Path="Shared/Shared.csproj">
$libraryMapping
  </Project>
</Solution>
"@ | Set-Content (Join-Path $destinationPath 'ReferencePlatforms.slnx')
