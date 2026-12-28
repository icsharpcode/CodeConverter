using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ICSharpCode.CodeConverter.CommandLine;
using ICSharpCode.CodeConverter.Common;
using ICSharpCode.CodeConverter.CSharp;
using ICSharpCode.CodeConverter.Tests.TestRunners;
using ICSharpCode.CodeConverter.Util;
using Microsoft.CodeAnalysis;
using Xunit;

namespace ICSharpCode.CodeConverter.Tests.CSharp;

/// <summary>
/// Converts a project in place in a temporary directory, since markup is overwritten
/// </summary>
public sealed class MarkupFileTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory();

    public void Dispose() => _dir.Delete(true);

    [Fact]
    public async Task XamlAndItsCodeBehindAsync()
    {
        WriteFile("Page.xaml", @"<Page x:Class=""ns.page"" x:ClassModifier=""Friend""><Ticker x:Name=""T1"" x:FieldModifier=""Private"" /></Page>");
        WriteFile("obj/Page.g.i.vb", @"Namespace Ns
    <Microsoft.VisualBasic.CompilerServices.DesignerGenerated> Partial Class Page
        Friend WithEvents T1 As Ticker
        Sub InitializeComponent()
            Me.T1 = New Ticker
        End Sub
    End Class
    <Microsoft.VisualBasic.CompilerServices.DesignerGenerated> Partial Class ExplicitConstructor
        Friend WithEvents T2 As Ticker
        Sub InitializeComponent()
            Me.T2 = New Ticker
        End Sub
    End Class
End Namespace
Class Ticker
    Event Tick()
    Sub Start()
    End Sub
End Class
Namespace Global.Microsoft.VisualBasic.CompilerServices ' Not public in the test's references
    Class DesignerGeneratedAttribute
        Inherits System.Attribute
    End Class
End Namespace");
        WriteFile("Page.xaml.vb", @"Namespace Ns
    Class Page
        Sub Page() Handles T1.Tick
        End Sub
    End Class
    Class Derived
        Inherits Page
        Sub OnTick() Handles T1.Tick
        End Sub
    End Class
    Class ExplicitConstructor
        Sub New()
            InitializeComponent()
            T2.Start() ' May raise the event, so must come after the subscription
        End Sub
        Sub OnTick() Handles T2.Tick
        End Sub
    End Class
End Namespace");

        await ConvertProjectAsync();

        Assert.Equal(@"<Page x:Class=""Root.Ns.PageType"" x:ClassModifier=""internal""><Ticker x:Name=""T1"" x:FieldModifier=""private"" /></Page>", ReadFile("Page.xaml"));
        OurAssert.EqualIgnoringNewlines(@"
namespace Root.Ns
{
    internal partial class PageType
    {
        public PageType()
        {
            InitializeComponent();
            T1.Tick += Page;
        }
        public void Page()
        {
        }
    }
    class Derived : PageType
    {
        public Derived()
        {
            T1.Tick += OnTick;
        }
        public void OnTick()
        {
        }
    }
    internal partial class ExplicitConstructor
    {
        public ExplicitConstructor()
        {
            this.InitializeComponent();
            T2.Tick += OnTick;
            this.T2.Start(); // May raise the event, so must come after the subscription
        }
        public void OnTick()
        {
        }
    }
}", ReadFile("Page.xaml.cs"));
    }

    [Fact]
    public async Task ConvertedFileNamedLikeGeneratedCodeKeepsEventPropertyAsync()
    {
        WriteFile("Service.vb", @"Class Service
    Event Tick()
    Private WithEvents t As Service
    Sub Start() Handles t.Tick
        t = New Service
    End Sub
End Class");

        await ConvertProjectAsync();

        Assert.Contains("_t = value;", ReadFile("Service.cs"));
    }

    [Fact]
    public async Task ApplicationDefinitionIsExplicitUnlessDisabledAsync()
    {
        WriteFile("Application.xaml", "<Application />");

        await ConvertProjectAsync();

        Assert.Contains(@"<ApplicationDefinition Include=""Application.xaml"" Condition=""'$(EnableDefaultApplicationDefinition)' != 'false'"" />", ReadFile("Project.csproj"));
    }

    [Theory]
    [InlineData("utf-8", false)]
    [InlineData("utf-8", true)]
    [InlineData("utf-16", true)]
    public async Task OnlyDirectiveAttributesChangeAsync(string encodingName, bool hasByteOrderMark)
    {
        const string rest = "\n<p Inherits='Root.page' title=\" CodeBehind='a.vb'\">é</p>\r\n";
        var encoding = Encoding.GetEncoding(encodingName);
        byte[] Encode(string s) => (hasByteOrderMark ? encoding.GetPreamble() : []).Concat(encoding.GetBytes(s)).ToArray();

        var once = await ConvertMarkupAsync("Page.aspx", Encode("<%@ Page CodeBehind='Page.aspx.vb'\n Inherits='Root.page' %>" + rest));
        var twice = await ConvertMarkupAsync("Page.aspx", once);

        Assert.Equal(Encode("<%@ Page CodeBehind='Page.aspx.cs'\n Inherits='Root.Page' %>" + rest), once);
        Assert.Equal(once, twice);
    }

    [Theory]
    [InlineData("Page.aspx", "iso-8859-1")] // Not decodable as UTF-8
    [InlineData("Page", "utf-8")] // Not markup
    public async Task OtherFilesAreLeftAloneAsync(string fileName, string encodingName)
    {
        var original = Encoding.GetEncoding(encodingName).GetBytes("<%@ Page Inherits='Root.page' %>é");
        Assert.Equal(original, await ConvertMarkupAsync(fileName, original));
    }

    private async Task<byte[]> ConvertMarkupAsync(string fileName, byte[] markup)
    {
        File.WriteAllBytes(PathTo(fileName), markup);
        WriteFile(fileName + ".vb", "Class Page\r\nEnd Class");
        await ConvertProjectAsync();
        return File.ReadAllBytes(PathTo(fileName));
    }

    private async Task ConvertProjectAsync()
    {
        WriteFile("Project.vbproj", @"<Project Sdk=""Microsoft.NET.Sdk"" />");
        var workspace = await ThreadSafeWorkspaceHelper.CreateAdhocWorkspace.GetValueAsync();
        var project = workspace.AddSolution(SolutionInfo.Create(SolutionId.CreateNewId(), VersionStamp.Default, PathTo("Solution.sln")))
            .AddProject(ProjectInfo.Create(ProjectId.CreateNewId(), VersionStamp.Default, "Project", "Project", LanguageNames.VisualBasic, PathTo("Project.vbproj"),
                compilationOptions: VisualBasicCompiler.CreateCompilationOptions("Root"), metadataReferences: DefaultReferences.NetStandard2))
            .Projects.Single();
        foreach (var path in Directory.GetFiles(_dir.FullName, "*.vb", SearchOption.AllDirectories)) {
            project = project.AddDocument(Path.GetFileName(path), File.ReadAllText(path), filePath: path).Project;
        }
        var results = SolutionConverter.CreateFor<VBToCSConversion>([project]).ConvertAsync();
        await ConversionResultWriter.WriteConvertedAsync(results, PathTo("Solution.sln"), _dir, false, false, new Progress<string>(), default);
    }

    private string PathTo(string relativePath) => Path.Combine(_dir.FullName, relativePath);
    private string ReadFile(string relativePath) => File.ReadAllText(PathTo(relativePath));

    private void WriteFile(string relativePath, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathTo(relativePath)));
        File.WriteAllText(PathTo(relativePath), contents);
    }
}
