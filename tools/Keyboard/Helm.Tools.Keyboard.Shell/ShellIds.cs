namespace Helm.Keyboard.Shell;

/// <summary>
/// What the shell knows, written out here so it depends on nothing that changes with the core. The ids are those of the
/// input method Helm Keyboard has always registered, so the shell takes the old DLL's place.
/// </summary>
internal static class ShellIds
{
    /// <summary>The shell's own version: the installer replaces an installed shell only when this changes.</summary>
    public const int Version = 1;

    public static readonly Guid Clsid = new("6710956b-fb8a-44c4-bedf-ed7b2bc5961e");
    public static readonly Guid Profile = new("9294b09c-ed79-41b8-98b6-a3ddb5151a74");
    /// <summary>English (US): Helm Keyboard is an English keyboard with a Vietnamese switch, on the US layout.</summary>
    public const ushort EnglishUs = 0x0409;
    public const string Name = "Helm Keyboard";

    /// <summary>
    /// A TSF global compartment Helm Keyboard changes after it installed a new core (any new VT_I4 value): every app's
    /// shell hears it and switches to the core core.txt now names.
    /// </summary>
    public static readonly Guid CoreChanged = new("ad55e637-4327-4f2d-b6b4-8368be5b87a5");

    /// <summary>Next to the shell's folders: the name of the current core's folder under core\ ("0.2.0-1a2b3c4d").</summary>
    public const string CoreFile = "core.txt";
    public const string CoreDll = "HelmKeyboardIme.dll";
    public const string CoreEntry = "HelmKeyboardIme_Create";

    public const int S_OK = 0;
    public const int S_FALSE = 1;
    public const int E_FAIL = unchecked((int)0x80004005);
    public const int E_NOTIMPL = unchecked((int)0x80004001);
    public const int CLASS_E_NOAGGREGATION = unchecked((int)0x80040110);
    public const int CLASS_E_CLASSNOTAVAILABLE = unchecked((int)0x80040111);

    public static readonly Guid TipKeyboard = new("34745c63-b2f0-4784-8b67-5e12c8701a31");
    public static readonly Guid ImmersiveSupport = new("13a016df-560b-46cd-947a-4c3af1e0e35d");
    public static readonly Guid SysTraySupport = new("25504fb4-7bab-4bc1-9c69-cf81890f0ef5");
    public static readonly Guid UiElementEnabled = new("49d2f9cf-1f5e-11d7-a6d3-00065b84435c");
    public static readonly Guid DisplayAttributeProvider = new("046b8c80-1647-40f7-9b21-b93b81aabc1b");
    public static readonly Guid InputProcessorProfiles = new("33c53a50-f456-4884-b049-85fd643ecfed");
    public static readonly Guid CategoryMgr = new("a4b544a1-438d-4b41-9325-869523e2d6c7");

    public static readonly Guid[] Categories = [TipKeyboard, ImmersiveSupport, SysTraySupport, UiElementEnabled, DisplayAttributeProvider];
}
