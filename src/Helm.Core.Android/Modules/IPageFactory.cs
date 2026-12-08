using Avalonia.Controls;

namespace Helm.Core.Modules;

/// <summary>
/// A module whose page is not a type in Helm's services but made by the module itself: a packaged tool
/// (docs/tool-packages.md), whose page comes from its own load context. The shell asks it instead of resolving
/// <see cref="IAndroidModule.PageType"/>.
/// </summary>
public interface IPageFactory
{
    Control CreatePage();
}
