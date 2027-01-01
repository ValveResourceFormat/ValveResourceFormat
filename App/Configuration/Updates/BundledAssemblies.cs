using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;

namespace ValveResourceFormat.App.Configuration;

/// <summary>Assemblies inside of the executable. .NET reads each from the path of the executable when code first needs it.</summary>
internal static class BundledAssemblies
{
    /// <summary>Loads all assemblies, because another build at the path of the executable makes later loads fail.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "A reference that was trimmed away is not used either")]
    public static void LoadAll()
    {
        // No assembly references the one that .NET loads for the lines of an error
        GC.KeepAlive(new StackTrace(fNeedFileInfo: true));

        HashSet<string> found = [];
        Queue<Assembly> loaded = new(AppDomain.CurrentDomain.GetAssemblies());

        while (loaded.TryDequeue(out var assembly))
        {
            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                if (!found.Add(reference.FullName))
                {
                    continue;
                }

                try
                {
                    loaded.Enqueue(Assembly.Load(reference));
                }
                catch (IOException)
                {
                    // An assembly that is not in the executable is missing before the swap too
                }
            }
        }
    }
}
