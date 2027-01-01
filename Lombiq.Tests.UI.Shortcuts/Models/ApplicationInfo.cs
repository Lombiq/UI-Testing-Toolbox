using System.Collections.Generic;
using System.Diagnostics;

namespace Lombiq.Tests.UI.Shortcuts.Models;

public class ApplicationInfo
{
    public required string AppRoot { get; set; }
    public required AssemblyInfo AssemblyInfo { get; set; }
    public required IEnumerable<ModuleInfo> Modules { get; set; }
}

[DebuggerDisplay("{AssemblyName}")]
public class AssemblyInfo
{
    public required string AssemblyName { get; set; }
    public required string AssemblyLocation { get; set; }
}

public class ModuleInfo : AssemblyInfo
{
    public IEnumerable<string> Assets { get; set; } = [];
}
