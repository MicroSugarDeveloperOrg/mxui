namespace MicroSugar.Mxui;

/// <summary>Optional preferences consumed by desktop window bridges.</summary>
internal interface IWindowActivationPolicy
{
    bool ShowActivated { get; }
    bool CanActivate { get; }
}
