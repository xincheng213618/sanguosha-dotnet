using System.Reflection;
using CardGame.Core;

internal static class ProgramRuntimeDependencyDirectionChecks
{
    internal static void Run()
    {
        var modules = ProgramRuntimeModuleCatalog.Default;
        var capabilities = ProgramCapabilityCatalog.Default;
        var targets = new Dictionary<Type, Type[]>();
        using var stream = typeof(ProgramRuntimeDependencyDirectionChecks).Assembly.GetManifestResourceStream(
            "CardGame.Core.Tests.Fixtures.runtime-module-dependency-directions.txt")
            ?? throw new InvalidOperationException("Missing runtime dependency allowances.");
        using var reader = new StreamReader(stream);
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        var allowed = new HashSet<(string From, string To)>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var names = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (names[0] == "=")
            {
                foreach (var name in names.Skip(1)) owners.Add(name, names[1]);
                continue;
            }
            foreach (var target in names.Skip(1)) allowed.Add((names[0], target));
        }

        var added = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var module in modules.Registrations)
        foreach (var dependency in module.Dependencies)
        foreach (var target in Targets(dependency))
        {
            var from = owners.GetValueOrDefault(module.Type.Name, module.Type.Name);
            var to = owners.GetValueOrDefault(target.Name, target.Name);
            if (from == to || to.StartsWith("CharacterShared", StringComparison.Ordinal)) continue;
            if ((owners.ContainsKey(to) || to.StartsWith("Character", StringComparison.Ordinal)) && !allowed.Contains((from, to)))
                added.Add($"{module.Type.Name} -> {target.Name} via {dependency.Name}");
        }
        if (added.Count > 0)
            throw new InvalidOperationException("New character runtime dependencies:\n" + string.Join('\n', added));

        Type[] Targets(Type dependency)
        {
            if (targets.TryGetValue(dependency, out var cached)) return cached;
            var result = new HashSet<Type>();
            if (modules.TryGetEntry(dependency, out var entry)) result.Add(entry.Owner);
            else if (dependency.GetCustomAttribute<ProgramRuntimeEntryAttribute>() is { } alias) result.Add(alias.Owner);
            else if (ProgramRuntimeModuleCatalog.IsDeclared(dependency)) result.Add(dependency);
            else if (dependency.IsInterface)
            {
                if (capabilities.TryResolve(dependency, out var capability)) result.Add(capability.DeferredModule ?? capability.Implementation);
                else foreach (var provider in modules.Registrations.Where(provider => dependency.IsAssignableFrom(provider.Type))) result.Add(provider.Type);
            }
            if (dependency.IsConstructedGenericType)
                foreach (var argument in dependency.GetGenericArguments()) result.UnionWith(Targets(argument));
            return targets[dependency] = result.ToArray();
        }
    }
}
