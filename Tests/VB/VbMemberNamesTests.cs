using System.Linq;
using ICSharpCode.CodeConverter.Common;
using ICSharpCode.CodeConverter.VB;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace ICSharpCode.CodeConverter.Tests.VB;

/// <summary>
/// A project referenced from the converted one comes in as a CompilationReference, so its types have syntax references
/// although they aren't converted. The conversion tests have a single project; the multi-project characterization
/// solution would need a new project and new expected output for every project in it.
/// </summary>
public class VbMemberNamesTests
{
    private const string OverridingNamedIndexer = @"using System.Runtime.CompilerServices;

public class NamedBase
{
    [IndexerName(""Foo"")]
    public virtual int this[int i] { get { return i; } }
}

public class OverridingBase : NamedBase
{
    public override int this[int i] { get { return 1; } }
}";

    [Fact]
    public void ReferencedProjectsOverridingIndexerKeepsItsMetadataName()
    {
        var referenced = CreateCompilation("Referenced", OverridingNamedIndexer);
        var converted = CreateCompilation("Converted", "public class Derived : OverridingBase { }", referenced.ToMetadataReference());

        Assert.Equal("Item", new VbMemberNames(converted).Of(Indexer(converted, "OverridingBase")));
    }

    [Fact]
    public void ConvertedProjectsOverridingIndexerTakesTheOverriddenName()
    {
        var converted = CreateCompilation("Converted", OverridingNamedIndexer);

        Assert.Equal("Foo", new VbMemberNames(converted).Of(Indexer(converted, "OverridingBase")));
    }

    [Fact]
    public void PartialTypesExplicitImplementationsInTwoFilesGetDistinctNames()
    {
        var first = CSharpSyntaxTree.ParseText("public interface I1 { int Count(); } public partial class C : I1 { int I1.Count() { return 1; } }", path: "First.cs");
        var second = CSharpSyntaxTree.ParseText("public interface I2 { int Count(); } public partial class C : I2 { int I2.Count() { return 2; } }", path: "Second.cs");
        var compilation = CSharpCompilation.Create("Converted", new[] { second, first }, DefaultReferences.NetStandard2, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var explicitImplementations = compilation.GetTypeByMetadataName("C").GetMembers().OfType<IMethodSymbol>().Where(m => m.ExplicitInterfaceImplementations.Any()).ToArray();

        var names = explicitImplementations.Select(new VbMemberNames(compilation).ExplicitImplementationNameOf).OrderBy(n => n).ToArray();

        Assert.Equal(new[] { "Count1", "Count2" }, names);
    }

    private static CSharpCompilation CreateCompilation(string assemblyName, string source, params MetadataReference[] references) =>
        CSharpCompilation.Create(assemblyName, new[] { CSharpSyntaxTree.ParseText(source) },
            DefaultReferences.NetStandard2.Concat(references), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    private static IPropertySymbol Indexer(Microsoft.CodeAnalysis.Compilation compilation, string typeName) =>
        compilation.GetTypeByMetadataName(typeName).GetMembers().OfType<IPropertySymbol>().Single(p => p.IsIndexer);
}
