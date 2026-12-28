using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample;

public partial class RenderSampleNumericInput
{
    public RenderSampleNumericInput()
    {
        InitializeModule(); ControlLayout.Children.Insert(0, new RenderSampleInputNumbers());
        Amount.ValueChanged += (_, _) => Status.Text = "Value=" + (Amount.Value?.ToString() ?? "null");
        ClearNumber.Click += (_, _) => Amount.Value = null;
        InvalidInput.Click += (_, _) => { Amount.Text = "invalid"; Status.Text = "Valid=" + Amount.CommitText() + "; previous Value=" + Amount.Value; };
        Commit.Click += (_, _) => Status.Text = "Valid=" + Amount.CommitText() + "; Value=" + Amount.Value;
    }
}
