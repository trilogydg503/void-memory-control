using VoidMemoryControl.Core;

namespace VoidMemoryControl.Tests;

/// <summary>Enforces the project boundaries from ARCHITECTURE.md §2.</summary>
[TestClass]
public sealed class ArchitectureTests
{
    [TestMethod]
    public void Core_DoesNotReferencePlatformOrUiAssemblies()
    {
        string[] forbidden =
        [
            "VoidMemoryControl.Windows",
            "VoidMemoryControl.App",
            "PresentationFramework",
            "PresentationCore",
            "WindowsBase",
        ];

        var referenced = typeof(CoreAssembly).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name)
            .ToArray();

        foreach (var name in forbidden)
        {
            CollectionAssert.DoesNotContain(referenced, name, $"Core must not depend on {name}.");
        }
    }
}
