#nullable enable

using System.Collections.ObjectModel;

using System.Reflection;

namespace CardGame.Core.EngineOwners;
internal static class CoreProgramNativeDrawReturnsDefinitions
{
internal static readonly Lazy<IReadOnlyDictionary<SkillProgramEffectOp, MethodInfo>> ProgramNativeDrawReturns = new(() =>
{
    var returns = new Dictionary<SkillProgramEffectOp, MethodInfo>();
    foreach (var method in GameEngine.RuntimeModuleMethods)
    {
        if (method.GetCustomAttribute<ProgramNativeDrawReturnAttribute>()is not { } registration)
            continue;
        if (registration.Operations.Count == 0 || method.IsStatic && !ProgramRuntimeModuleCatalog.IsDeclaredStaticHandler(method) || method.IsGenericMethod || method.ReturnType != typeof(void) || !method.GetParameters().Select(p => p.ParameterType).SequenceEqual([typeof(ProgramSkillFrame), typeof(NativeDrawOutcome)]))
            throw new InvalidOperationException("A native program draw return has an invalid signature.");

        foreach (var op in registration.Operations)
            if (!Enum.IsDefined(op) || !returns.TryAdd(op, method))
                throw new InvalidOperationException("A native program draw return has an unknown or duplicate operation.");
    }

    // Typed recast selectors share the paid group's native return, including
    // its draw count and original source validation. No selector may replace it.
    var recast = returns[SkillProgramEffectOp.RecastBoundCards];
    foreach (var operation in ProgramOperationCatalog.Default.BoundRecastSources)
        if (!returns.TryAdd(operation, recast))
            throw new InvalidOperationException($"Bound recast '{operation}' already has a native draw return.");

    return new ReadOnlyDictionary<SkillProgramEffectOp, MethodInfo>(returns);
}, true);
}
