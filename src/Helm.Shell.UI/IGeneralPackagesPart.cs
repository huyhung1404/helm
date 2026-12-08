namespace Helm.General;

/// <summary>
/// General → Tools' part about tool packages (docs/tool-packages.md), given by the platform that loads them. The view is
/// made once, when General is made; null when this device has no tool package.
/// </summary>
public interface IGeneralPackagesPart
{
    object? CreateView();
}
