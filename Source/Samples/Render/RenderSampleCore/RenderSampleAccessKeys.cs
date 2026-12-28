using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Shared native/Skia mnemonic example; XAML and CSS compile into static setup code.</summary>
public partial class RenderSampleAccessKeys
{
    private int _saves;
    public RenderSampleAccessKeys()
    {
        InitializeModule();
        SaveButton.Click += (_, e) => AccessKeyStatus.Text = $"Saved {++_saves}; keyboard origin={e.IsKeyboardOriginated}";
        CheckButton.Click += (_, _) => AccessKeyStatus.Text = $"Checked={CheckButton.IsChecked}";
        DuplicateOne.GotFocus += (_, _) => AccessKeyStatus.Text = "Duplicate 1 focused; Alt+D cycles without clicking.";
        DuplicateTwo.GotFocus += (_, _) => AccessKeyStatus.Text = "Duplicate 2 focused; Alt+D cycles without clicking.";
        RenameButton.Click += (_, _) =>
        {
            RenameButton.Content = Equals(RenameButton.Content, "_Rename") ? "_Update" : "_Rename";
            AccessKeyStatus.Text = $"Mnemonic updated: {RenameButton.Content}";
        };
    }
}
