# Uses the same frozen feed, isolated cache and template hive as the MXAML consumers.
foreach ($kind in @('single','multi')) {
    $name="CSharp$kind"; $created=Join-Path $consumerRoot $name
    $create=@('new',"mxui.$kind",'-n',$name,'-o',$created,'--backend',$backend,'--markup','csharp','--debug:custom-hive',$hive)
    $create+=@('--platform',$platformArgument)
    Invoke-DotNet "csharp-create-$kind" $create $consumerRoot
    $shared=if($kind -eq 'single'){$created}else{Join-Path $created "$name.Shared"}
    $uiProject=Join-Path $shared $(if($kind -eq 'single'){"$name.csproj"}else{"$name.Shared.csproj"})
    $project=if($kind -eq 'single'){$uiProject}else{Join-Path $created "$name.$multiHost/$name.$multiHost.csproj"}
    if ($kind -eq 'multi') { Set-PreviewMultiFramework @($uiProject,$project) }
    if(Test-Path (Join-Path $shared 'Views/MainView.mxaml')){throw 'C# template unexpectedly includes MainView.mxaml.'}
    [xml]$xml=Get-Content $uiProject -Raw
    $group=$xml.CreateElement('ItemGroup');$reference=$xml.CreateElement('PackageReference')
    $reference.SetAttribute('Include','Preview.Components');$reference.SetAttribute('Version','1.0.0-preview.1');[void]$group.AppendChild($reference);[void]$xml.Project.AppendChild($group);$xml.Save($uiProject)
    @"
using MicroSugar.Mxui.CSharpMarkup;
[assembly: GenerateMarkup(typeof(Preview.Components.ReleaseBadge), Namespace="$name.Generated", ClassName="CustomUI")]
"@ | Set-Content (Join-Path $shared 'CustomerMarkup.cs') -Encoding utf8
    $view=Join-Path $shared 'Views/MainView.cs';$code=[IO.File]::ReadAllText($view)
    $code="using static $name.Generated.CustomUI;`n"+$code.Replace('Children.Add(VStack(', 'Children.Add(VStack(ReleaseBadge().BadgeText("Generated third-party property").Content("Package factory"),')
    [IO.File]::WriteAllText($view,$code)
    $properties = $previewBuildProperties
    if($kind -eq 'single'){$properties+="-p:MxuiPlatform=$Profile"}
    if($kind -eq 'single' -or $Profile -eq 'HarmonyOS'){$properties+="-p:MxuiTargetFramework=$ConsumerFramework"}
    if($Profile -in @('WinForms','WinUI')){$properties+="-p:PlatformTarget=$Architecture";if($kind -eq 'single'){$properties+="-p:MxuiArchitecture=$Architecture"}}
    foreach($configuration in @('Debug','Release')) { Invoke-DotNet "csharp-build-$kind-$configuration" (@('build',$project,'-c',$configuration)+$properties) $consumerRoot }
    $publish=Join-Path $consumerRoot "$name-publish"
    Invoke-PreviewDelivery $project $properties $publish "csharp-publish-$kind"
    if(Get-ChildItem $publish -Recurse -File | Where-Object Name -Match '^(Mxui\.HotReload|Mxui\.CSharpMarkup\.Generator|Microsoft\.CodeAnalysis.*)\.dll$'){throw 'C# tooling leaked into Release output.'}
    if($Profile -eq 'Wasm'){[void](Test-PreviewWasmPublish $publish $Mode)}
    $report.cases+=@{name="csharp-pure-package-$kind";status='passed';thirdPartyGenerator=$true;debugAndRelease=$true;publish=$true;aot=$false;deviceRun=$false}
    Save-Report
}
