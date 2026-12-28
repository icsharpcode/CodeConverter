using ICSharpCode.CodeConverter.CSharp.ByRefArguments;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;
using ICSharpCode.CodeConverter.CSharp.OnError;
using LangVersion = Microsoft.CodeAnalysis.CSharp.LanguageVersion;

namespace ICSharpCode.CodeConverter.CSharp;

/// <remarks>
/// Can be stateful, need a new one for each project
/// </remarks>
internal class VBToCSProjectContentsConverter : IProjectContentsConverter
{
    private readonly ConversionOptions _conversionOptions;
    private readonly bool _useProjectLevelWinformsAdjustments;
    private CSharpCompilation _csharpViewOfVbSymbols;
    private Dictionary<string, string> _designerToResxRelativePath;
    private Project _convertedCsProject;
    private Project _projectBeforeRenames;

    private Project _csharpReferenceProject;
    private readonly IProgress<ConversionProgress> _progress;
    private readonly CancellationToken _cancellationToken;
    private ILookup<ITypeSymbol, ITypeSymbol> _typeToInheritors;
    private IFieldMutationOracle _fieldMutations;
    private ErrUsage _errUsage;

    public VBToCSProjectContentsConverter(ConversionOptions conversionOptions,
        bool useProjectLevelWinformsAdjustments,
        IProgress<ConversionProgress> progress, CancellationToken cancellationToken)
    {
        _conversionOptions = conversionOptions;
        _useProjectLevelWinformsAdjustments = useProjectLevelWinformsAdjustments;
        _progress = progress;
        _cancellationToken = cancellationToken;
        OptionalOperations = new OptionalOperations(conversionOptions.AbandonOptionalTasksAfter, progress, cancellationToken);
    }

    public OptionalOperations OptionalOperations { get; }

    public string RootNamespace => _conversionOptions.RootNamespaceOverride ??
                                   ((VisualBasicCompilationOptions)SourceProject.CompilationOptions).RootNamespace;

    public async Task InitializeSourceAsync(Project project)
    {
        _projectBeforeRenames = project;
        project = await ClashingMemberRenamer.RenameClashingSymbolsAsync(project, _cancellationToken);
        var cSharpCompilationOptions = CSharpCompiler.CreateCompilationOptions().WithOverflowChecks(project.CompilationOptions.CheckOverflow);
        _convertedCsProject = project.ToProjectFromAnyOptions(cSharpCompilationOptions, CSharpCompiler.ParseOptions);
        _csharpReferenceProject = await project.CreateReferenceOnlyProjectFromAnyOptionsAsync(cSharpCompilationOptions, CSharpCompiler.ParseOptions, _cancellationToken);
        _csharpViewOfVbSymbols = (CSharpCompilation)await _csharpReferenceProject.GetCompilationAsync(_cancellationToken);
        _designerToResxRelativePath = project.ReadVbEmbeddedResources().ToDictionary(r => r.LastGenOutput, r => r.RelativePath);
        SourceProject = await WithProjectLevelWinformsAdjustmentsAsync(project);
        _fieldMutations = new FieldWriteAnalysis(await SourceProject.GetCompilationAsync(_cancellationToken));
        _errUsage = new ErrUsage(SourceProject);

        var compilation = await project.GetCompilationAsync(_cancellationToken);
#pragma warning disable RS1024 // Compare symbols correctly - analzyer bug, I'm intentionally using my own comparer, not the default ambiguous one. The default comparer wouldn't manage with cross-compilation comparison in all cases
        _typeToInheritors = compilation.GetAllNamespacesAndTypes().OfType<ITypeSymbol>()
            .Where(t => t.BaseType?.IsDefinedInSource() == true)
            .ToLookup(t => t.BaseType, TypeSymbolFullNameComparer.Instance);
#pragma warning restore RS1024 // Compare symbols correctly
    }

    private class TypeSymbolFullNameComparer : IEqualityComparer<ITypeSymbol>
    {
        public static readonly IEqualityComparer<ITypeSymbol> Instance = new TypeSymbolFullNameComparer();
        public bool Equals(ITypeSymbol x, ITypeSymbol y) => x.GetFullMetadataName().Equals(y.GetFullMetadataName(), StringComparison.Ordinal);
        public int GetHashCode(ITypeSymbol obj) => obj.GetFullMetadataName().GetHashCode();
    }

    private async Task<Project> WithProjectLevelWinformsAdjustmentsAsync(Project project)
    {
        if (!_useProjectLevelWinformsAdjustments) return project;
        return await project.WithAdditionalDocs(_designerToResxRelativePath.Values)
            .WithMarkupDocs()
            .WithRenamedMergedMyNamespaceAsync(_cancellationToken);
    }

    public string LanguageVersion { get { return LangVersion.Latest.ToDisplayString(); } }

    public Project SourceProject { get; private set; }

    public async Task<SyntaxNode> SingleFirstPassAsync(Document document)
    {
        return await VisualBasicConverter.ConvertCompilationTreeAsync(document, _csharpViewOfVbSymbols, _csharpReferenceProject, OptionalOperations, _typeToInheritors, _fieldMutations, _errUsage, _cancellationToken);
    }

    public async Task<(Project project, List<WipFileConversion<DocumentId>> firstPassDocIds)> GetConvertedProjectAsync(WipFileConversion<SyntaxNode>[] firstPassResults)
    {
        var projDirPath = SourceProject.GetDirectoryPath();
        var (project, docIds) = _convertedCsProject.WithDocuments(firstPassResults.Select(r => r with {TargetPath = GetTargetPath(projDirPath, r)}).ToArray());
        if (_useProjectLevelWinformsAdjustments) project = await project.RenameMergedNamespacesAsync(_progress, _cancellationToken);
        return (project, docIds);
    }

    private string GetTargetPath(string projDirPath, WipFileConversion<SyntaxNode> r)
    {
        return _designerToResxRelativePath.ContainsKey(GetPathRelativeToProject(projDirPath, r.SourcePath)) ? Path.Combine(projDirPath, Path.GetFileName(r.TargetPath)) : null;
    }

    private static string GetPathRelativeToProject(string projDirPath, string p)
    {
        return p.Replace(projDirPath, "").TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    public async IAsyncEnumerable<ConversionResult> GetAdditionalConversionResultsAsync(IReadOnlyCollection<TextDocument> additionalDocumentsToConvert, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string projDirPath = SourceProject.GetDirectoryPath();
        foreach (var doc in additionalDocumentsToConvert) {
            if (SourceProject.Documents.FirstOrDefault(d => d.GetMarkupPath() == doc.FilePath) is { } codeBehind) {
                var original = await doc.GetTextAsync(cancellationToken);
                string markup = original.ToString();
                string newMarkup = await ConvertMarkupAsync(markup, codeBehind.Id);
                bool wasDecoded = !markup.Contains('\uFFFD');
                if (wasDecoded && newMarkup != markup) {
                    yield return new ConversionResult(newMarkup) { SourcePathOrNull = doc.FilePath, TargetPathOrNull = doc.FilePath, EncodingOrNull = original.Encoding };
                }
                continue;
            }
            string newPath = Path.Combine(projDirPath, Path.GetFileName(doc.FilePath));
            if (Path.GetExtension(doc.FilePath).Equals(".resx", StringComparison.OrdinalIgnoreCase) && newPath != doc.FilePath) {
                string newText = RebaseResxPaths(projDirPath, Path.GetDirectoryName(doc.FilePath), (await doc.GetTextAsync(cancellationToken)).ToString());
                yield return new ConversionResult(newText) {
                    SourcePathOrNull = doc.FilePath,
                    TargetPathOrNull = newPath
                };
            }
        }
    }

    /// <summary>
    /// Markup names its code-behind class. In VB, x:Class is relative to the root namespace, and case is ignored. C# needs the exact full name.
    /// </summary>
    private async Task<string> ConvertMarkupAsync(string markup, DocumentId codeBehindId)
    {
        var vbNames = await GetTypeNamesAsync(_projectBeforeRenames.GetDocument(codeBehindId));
        var csNames = await GetTypeNamesAsync(SourceProject.GetDocument(codeBehindId));
        var csNameByVbName = vbNames.Zip(csNames, (vb, cs) => (vb, cs)).ToLookup(n => n.vb, n => n.cs, StringComparer.OrdinalIgnoreCase);
        const string inDirective = @"<%@(?:(?!%>)[\s\S])*\s";
        string rootPrefix = string.IsNullOrEmpty(RootNamespace) ? "" : RootNamespace + ".";

        markup = ReplaceAttributeValue(markup, @"\sx:Class", name => csNameByVbName[rootPrefix + name].FirstOrDefault() ?? name);
        markup = ReplaceAttributeValue(markup, inDirective + "Inherits", name => csNameByVbName[name].FirstOrDefault() ?? name);
        markup = ReplaceAttributeValue(markup, @"\sx:(?:Class|Field)Modifier", vbModifier => vbModifier.ToLowerInvariant().Replace("friend", "internal"));
        return ReplaceAttributeValue(markup, inDirective + "CodeBehind", path => Regex.Replace(path, @"\.vb$", ".cs", RegexOptions.IgnoreCase));
    }

    private static string ReplaceAttributeValue(string markup, string attributeNamePattern, Func<string, string> convert) =>
        Regex.Replace(markup, $@"(?<={attributeNamePattern}\s*=\s*([""']))[^""']*(?=\1)", m => convert(m.Value), RegexOptions.IgnoreCase);

    private async Task<IEnumerable<string>> GetTypeNamesAsync(Document document)
    {
        var semanticModel = await document.GetSemanticModelAsync(_cancellationToken);
        var root = await document.GetSyntaxRootAsync(_cancellationToken);
        return root.DescendantNodes().OfType<VBSyntax.TypeBlockSyntax>().Select(t => semanticModel.GetDeclaredSymbol(t.BlockStatement).GetFullMetadataName());
    }

    private static string RebaseResxPaths(string projDirPath, string resxDirPath, string originalResx)
    {
        var xml = XDocument.Parse(originalResx);
        var xmlNs = xml.Root.GetDefaultNamespace();
        var fileRefValues = xml.Descendants(xmlNs + "data")
            .Where(a => a.Attribute("type")?.Value == "System.Resources.ResXFileRef, System.Windows.Forms")
            .Select(d => d.Element(xmlNs + "value"));
        foreach (var fileRefValue in fileRefValues) {
            var origValueParts = fileRefValue.Value.Split(';');
            string newRelativePath = GetPathRelativeToProject(projDirPath, Path.GetFullPath(Path.Combine(resxDirPath, origValueParts[0].Replace('\\', Path.DirectorySeparatorChar))));
            fileRefValue.Value = string.Join(";", newRelativePath.Replace('/', '\\').Yield().Concat(origValueParts.Skip(1)));
        }
        return xml.Declaration + Environment.NewLine + xml;
    }
}