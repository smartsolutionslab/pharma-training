using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// A search returns any record of a module's index to whoever asks, and every signed-in user may call every module's
/// agents, so a module's index holds only what every caller of its agents may see. Every type of a module whose code
/// calls <see cref="ModuleVectorIndex{TContext}.IndexAsync"/> or <see cref="ModuleVectorIndex{TContext}.ReplaceAsync"/>, in its own methods and constructors or in the
/// compiler-generated types nested in it (lambda closures, async state machines), which count as the type they are
/// nested in, carries <see cref="IndexesWhatEveryCallerMaySeeAttribute"/> with a reason. Searching alone needs nothing.
/// </summary>
public sealed class VectorIndexesHoldWhatEveryCallerMaySee : IArchitectureRule
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly string[] IndexMethods = [nameof(ModuleVectorIndex<>.IndexAsync), nameof(ModuleVectorIndex<>.ReplaceAsync)];

    /// <summary>Compared by name: the module assemblies are loaded from the test output, beside this one.</summary>
    private static readonly string Index = typeof(ModuleVectorIndex<>).FullName!;

    private static readonly string Declaration = typeof(IndexesWhatEveryCallerMaySeeAttribute).FullName!;

    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(code => code.Value);

    public string Description => "A type that indexes into a module's ModuleVectorIndex is [IndexesWhatEveryCallerMaySee(\"…\")] with a reason: a search returns any record of the index to every caller of the module's agents.";

    public RuleScope Scope(ArchitectureModel model) => RuleScope.OfModules(model);

    public RuleProbe Probe => RuleProbe.Planting(
        "src/Modules/Planted/Planted.Infrastructure/PlantedIndexer.cs",
        """
        using System.Threading;
        using System.Threading.Tasks;
        using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;

        namespace SmartSolutionsLab.PharmaTraining.Modules.Planted.Infrastructure;

        public sealed class PlantedIndexer(ModuleVectorIndex<PlantedDbContext> index)
        {
            public async Task IndexAsync(CancellationToken cancellationToken) =>
                await index.IndexAsync("key", "text", cancellationToken);
        }
        """).With(
        "src/Modules/Planted/Planted.Infrastructure/PlantedDbContext.cs",
        """
        using Microsoft.EntityFrameworkCore;
        using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;

        namespace SmartSolutionsLab.PharmaTraining.Modules.Planted.Infrastructure;

        public sealed class PlantedDbContext(
            DbContextOptions<PlantedDbContext> options,
            ModuleDbContextDependencies dependencies) : ModuleDbContext(options, dependencies, "planted");
        """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        List<string> violations = [];
        var types = model.ModuleAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => !IsCompilerGenerated(type))
            .OrderBy(type => type.FullName, StringComparer.Ordinal);
        foreach (var type in types)
        {
            var contexts = IndexedContexts(type).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            if (contexts.Count == 0) continue;

            var reason = ReasonOf(type);
            if (reason is null)
            {
                violations.AddRange(contexts.Select(context => $"{type.FullName} indexes into {context}'s embeddings without [IndexesWhatEveryCallerMaySee]: whatever a module's index holds can reach every caller of its agents (today every signed-in user), so index only what each of them may see and say why, or filter the search first (docs/adr/0059)."));
            }
            else if (string.IsNullOrWhiteSpace(reason))
            {
                violations.Add($"{type.FullName} is [IndexesWhatEveryCallerMaySee] without a reason: say why every caller of the module's agents may see what it indexes.");
            }
        }

        return violations;
    }

    /// <summary>Generated code the compiler nests in a type; the type itself counts for it.</summary>
    private static bool IsCompilerGenerated(Type type) =>
        type.DeclaringType is not null && type.IsDefined(
            typeof(CompilerGeneratedAttribute),
            inherit: false);

    /// <summary>The reason the type's declaration gives, or null when it has none; read by name, as the module assemblies are loaded beside this one.</summary>
    private static string? ReasonOf(Type type) =>
        type.GetCustomAttributesData()
            .Where(attribute => attribute.AttributeType.FullName == Declaration)
            .Select(attribute => attribute.ConstructorArguments[0].Value as string ?? string.Empty)
            .FirstOrDefault();

    /// <summary>The names of the DbContexts whose index the type's code, its generated nested types included, calls IndexAsync or ReplaceAsync on.</summary>
    private static IEnumerable<string> IndexedContexts(Type type) =>
        WithGenerated(type)
            .SelectMany(candidate => candidate.GetMethods(Declared).Cast<MethodBase>().Concat(candidate.GetConstructors(Declared)))
            .SelectMany(MethodsCalled)
            .Where(called => IndexMethods.Contains(called.Name)
                && called.DeclaringType is { IsGenericType: true } owner
                && owner.GetGenericTypeDefinition().FullName == Index)
            .Select(called => called.DeclaringType!.GetGenericArguments()[0].Name);

    private static IEnumerable<Type> WithGenerated(Type type) =>
        type.GetNestedTypes(Declared).Where(IsCompilerGenerated).SelectMany(WithGenerated).Prepend(type);

    /// <summary>The methods a method body calls or loads.</summary>
    private static IEnumerable<MethodBase> MethodsCalled(MethodBase method)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray() ?? [];
        var typeArguments = method.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericArguments() : null;
        var methodArguments = method is MethodInfo { IsGenericMethod: true } ? method.GetGenericArguments() : null;

        var position = 0;
        while (position < il.Length)
        {
            var twoBytes = il[position] == 0xFE;
            var code = OpCodesByValue[twoBytes ? unchecked((short)(0xFE00 | il[position + 1])) : il[position]];
            position += twoBytes ? 2 : 1;

            if (code.OperandType == OperandType.InlineMethod
                && method.Module.ResolveMember(
                    BitConverter.ToInt32(il, position),
                    typeArguments,
                    methodArguments) is MethodBase called)
            {
                yield return called;
            }

            position += OperandSize(code, il, position);
        }
    }

    private static int OperandSize(
        OpCode code,
        byte[] il,
        int position) => code.OperandType switch
        {
            OperandType.InlineNone => 0,
            OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
            OperandType.InlineVar => 2,
            OperandType.InlineI8 or OperandType.InlineR => 8,
            OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, position)),
            _ => 4,
        };
}
