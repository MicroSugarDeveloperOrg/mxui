using System.Diagnostics;
using System.Globalization;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
namespace ApplicationServices.Tests;


public sealed partial class SystemLanguageControlTextTests
{
    private sealed class Source : PlatformSystemLanguageSource
    {
        public string? Language="en";public int Starts,Stops;
        protected override string? ReadLanguage()=>Language;
        protected override void StartCore()=>Starts++;
        protected override void StopCore()=>Stops++;
        public void Change(string language){Language=language;Refresh();}
    }
    private static readonly (string Key, string English, string Chinese)[] FolderSelectionText =
    [
        ("FileDialog.UseThisFolder", "Use This Folder", "使用此文件夹"),
        ("FileDialog.NoSubfolders", "No subfolders", "没有子文件夹"),
        ("FileDialog.ConfirmSubfolders", "Confirm Selection", "确认所选"),
        ("FileDialog.SharedFolderAccess",
            "Only the folders you select are returned. Android grants access to the entire parent folder.",
            "仅返回选中的文件夹。Android 会授予对整个父文件夹的访问权限。"),
        ("Common.Cancel", "Cancel", "取消"),
    ];
}
