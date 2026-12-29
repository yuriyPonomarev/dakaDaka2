// Read the Editor compilation inputs, never build or execute the Unity project.
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text.Json;

var spec = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(args[0]))!;
var bee = args[1];
var projects = spec.Values.Distinct().ToHashSet();
var sources = spec.Keys.OrderBy(x => x, StringComparer.Ordinal).ToArray();
var idx = sources.Select((s,i) => (s,i)).ToDictionary(x => x.s, x => x.i);
var compiled = new Dictionary<string, CSharpCompilation>();
var cache = new Dictionary<string, MetadataReference>();
var links = new Dictionary<int,int>[sources.Length];
var externals = new Dictionary<string,int>[sources.Length];
var names = sources.Select(f => spec[f]).ToArray();
var labels = new string[sources.Length][];
var facts = new Dictionary<string,ActionRef>[sources.Length];
var signals = new List<Signal>[sources.Length];
var pending = new List<string>();
var layoutErrors = new List<string>();
var building = new HashSet<string>();

CSharpCompilation Build(string name)
{
    if (compiled.TryGetValue(name, out var c)) return c;
    if (!building.Add(name)) throw new InvalidDataException("Cyclic assembly references");
    var path = Path.Combine(bee, name + ".rsp");
    var rsp = File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>();
    if (rsp.Length == 0) pending.Add(name);
    var symbols = rsp.Where(x => x.StartsWith("-define:")).Select(x => x.Substring(8)).ToList();
    var opt = new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols:symbols);
    var refs = new List<MetadataReference>();
    foreach (var r in rsp.Where(x => x.StartsWith("-r:")).Select(x => x.Substring(3).Trim('"')).Distinct())
    {
        var title = Path.GetFileName(r).Replace(".ref.dll","").Replace(".dll","");
        if (projects.Contains(title))
        {
            refs.Add(Build(title).ToMetadataReference());
            continue;
        }
        if (!File.Exists(r)) continue;
        if (!cache.TryGetValue(r, out var a)) cache[r] = a = MetadataReference.CreateFromFile(r);
        refs.Add(a);
    }
    var trees = sources.Where(f => spec[f] == name)
        .Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f),opt,f)).ToArray();
    if (name == "Emberdelve.Components")
    {
        // The Editor bakes the subscene even for a non-Development Player. Compare
        // physical fields, not source text: diagnostics inside methods are harmless.
        var common = symbols.Where(x => !x.StartsWith("UNITY_EDITOR",StringComparison.Ordinal)
            && x != "DEVELOPMENT_BUILD" && x != "EMBER_RAID_SAMPLE").ToArray();
        foreach (var tree in trees)
        {
            if (!tree.GetRoot().ContainsDirectives) continue;
            var baked = Fields(tree);
            foreach (var (flavor, defines) in new[] {
                ("Release",common), ("Development",common.Append("DEVELOPMENT_BUILD").ToArray()),
                ("RaidSample",common.Append("EMBER_RAID_SAMPLE").ToArray()) })
            {
                var player = CSharpSyntaxTree.ParseText(tree.GetText(),opt.WithPreprocessorSymbols(defines),tree.FilePath);
                var actual = Fields(player);
                if (baked.SequenceEqual(actual)) continue;
                var changed = baked.Except(actual).Concat(actual.Except(baked)).FirstOrDefault();
                layoutErrors.Add($"{tree.FilePath}: ECS field layout differs between baking Editor and {flavor}: {changed ?? "field order"}");
            }
        }
    }
    building.Remove(name);
    return compiled[name] = CSharpCompilation.Create(name,trees,refs,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,allowUnsafe:true));
}

foreach (var a in projects) Build(a);
foreach (var c in compiled.Values)
{
    Parallel.ForEach(c.SyntaxTrees, new ParallelOptions {MaxDegreeOfParallelism=2}, t =>
    {
        int i = idx[t.FilePath];
        links[i] = new();
        facts[i] = new();
        signals[i] = new();
        externals[i] = new();
        var model = c.GetSemanticModel(t);
        labels[i] = t.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>()
            .Select(x => x.Identifier.ValueText).Distinct().ToArray();
        foreach (var n in t.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
        {
            var s = model.GetSymbolInfo(n).Symbol;
            if (s is null or INamespaceSymbol or ILocalSymbol or IParameterSymbol) continue;
            if (s.ContainingAssembly is IAssemblySymbol src && !projects.Contains(src.Name)
                && !externals[i].ContainsKey(src.Name))
                externals[i][src.Name] = n.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            // Bind the invoked member, not the receiver or unrelated names inside an argument.
            SyntaxNode access = n.Parent is MemberAccessExpressionSyntax ma && ma.Name == n ? ma :
                n.Parent is MemberBindingExpressionSyntax mb ? mb : n;
            var call = access.Parent as InvocationExpressionSyntax;
            var assignment = access.Parent as AssignmentExpressionSyntax;
            string kind = null;
            if (call?.Expression == access && s is IMethodSymbol method)
            {
                kind = "call";
                var owner = method.ContainingType?.ToDisplayString();
                if (method.Name == "GetComponent" || method.Name == "AddComponent" ||
                    method.Name == "GetComponentInChildren" || method.Name == "GetComponentInParent")
                {
                    if (method.TypeArguments.FirstOrDefault() is ITypeSymbol component)
                    {
                        foreach (var loc in component.OriginalDefinition.Locations)
                            if (loc.SourceTree is {} srcTree && idx.TryGetValue(srcTree.FilePath,out var j) && i!=j)
                            {
                                string op = method.Name == "AddComponent" ? "attach" : "find";
                                facts[i].TryAdd(j+op,new(j,op,method.Name+"<"+component.Name+">",Line(n)));
                            }
                    }
                }
                string role = (owner,method.Name) switch
                {
                    ("UnityEngine.Resources","Load" or "LoadAll") => "load",
                    ("UnityEngine.SceneManagement.SceneManager","LoadScene" or "LoadSceneAsync") => "scene",
                    _ => null
                };
                if (role != null && call.ArgumentList.Arguments.Count>0 &&
                    model.GetConstantValue(call.ArgumentList.Arguments[0].Expression) is { HasValue:true, Value:string name } &&
                    name.Length is > 0 and < 180)
                    signals[i].Add(new(role,name,Line(n)));
            }
            else if (s is IEventSymbol && assignment?.Left == access && assignment.IsKind(SyntaxKind.AddAssignmentExpression))
                kind = "subscribe";
            else if ((s is IPropertySymbol || s is IFieldSymbol) && assignment?.Left == access)
                kind = "write";
            else if (s is INamedTypeSymbol && access.Parent is ObjectCreationExpressionSyntax)
                kind = "new";
            foreach (var loc in s.OriginalDefinition.Locations)
            {
                if (loc.SourceTree is not {} tree || !idx.TryGetValue(tree.FilePath,out var j) || i==j) continue;
                if (kind != null)
                {
                    var member = s.ContainingType == null ? s.Name : s.ContainingType.Name+"."+s.Name;
                    facts[i].TryAdd(j+kind,new(j,kind,member,Line(n)));
                }
                if (!links[i].ContainsKey(j))
                    links[i][j] = n.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            }
        }
    });
}
File.WriteAllText(args[2],JsonSerializer.Serialize(new{sources,names,links,labels,externals,pending,layoutErrors,
    actions=facts.Select(f => f.Values),signals}));

static string[] Fields(SyntaxTree tree)
{
    var fields = new List<string>();
    foreach (var type in tree.GetRoot().DescendantNodes().OfType<StructDeclarationSyntax>())
    {
        var owner = string.Join(".",type.AncestorsAndSelf().OfType<BaseTypeDeclarationSyntax>()
            .Reverse().Select(t => t.Identifier.ValueText));
        foreach (var member in type.Members)
        {
            if (member.Modifiers.Any(SyntaxKind.StaticKeyword) || member.Modifiers.Any(SyntaxKind.ConstKeyword)) continue;
            if (member is FieldDeclarationSyntax field)
                foreach (var variable in field.Declaration.Variables)
                    fields.Add($"{owner}.{variable.Identifier.ValueText}: {field.Declaration.Type.WithoutTrivia()}");
            else if (member is PropertyDeclarationSyntax prop && prop.AccessorList?.Accessors.Any(a =>
                a.Body == null && a.ExpressionBody == null) == true)
                fields.Add($"{owner}.{prop.Identifier.ValueText}: {prop.Type.WithoutTrivia()}");
        }
    }
    return fields.ToArray();
}

static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
record ActionRef(int Target,string Kind,string Member,int Line);
record Signal(string Role,string Name,int Line);

