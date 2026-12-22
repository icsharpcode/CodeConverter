using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using ICSharpCode.CodeConverter.Common;
using ICSharpCode.CodeConverter.Tests.Compilation;
using Microsoft.VisualStudio.Threading;
using Xunit;
using Xunit.Sdk;

namespace ICSharpCode.CodeConverter.Tests.TestRunners;

internal class SelfVerifyingTestFactory
{
    /// <summary>
    /// Returns facts which when executed, ensure the source Fact succeeds, then convert it, and ensure the target Fact succeeds too.
    /// </summary>
    public static IEnumerable<NamedTest> GetSelfVerifyingFacts<TSourceCompiler, TTargetCompiler, TLanguageConversion>(string testFilepath)
        where TSourceCompiler : ICompiler, new() where TTargetCompiler : ICompiler, new() where TLanguageConversion : ILanguageConversion, new()
    {
        var sourceFileText = File.ReadAllText(testFilepath, Encoding.UTF8);
        var sourceCompiler = new TSourceCompiler();
        var syntaxTree = sourceCompiler.CreateTree(sourceFileText).WithFilePath(Path.GetFullPath(testFilepath));
        var compiledSource = sourceCompiler.AssemblyFromCode(syntaxTree, AdditionalReferences);
        var runnableTestsInSource = XUnitFactDiscoverer.GetNamedFacts(compiledSource).ToList();
        Assert.NotEmpty(runnableTestsInSource);

        return GetSelfVerifyingFacts<TTargetCompiler, TLanguageConversion>(sourceFileText, runnableTestsInSource);
    }

    private static IEnumerable<NamedTest> GetSelfVerifyingFacts<TTargetCompiler, TLanguageConversion>(string sourceFileText,
        List<NamedTest> runnableTestsInSource) where TTargetCompiler : ICompiler, new()
        where TLanguageConversion : ILanguageConversion, new()
    {
        // Lazy to avoid confusing test runner on error, but also avoid calculating multiple times
        var conversionResultAsync = new AsyncLazy<ConversionResult>(() => {
            var xUnitReferences = DefaultReferences.With(typeof(FactAttribute).Assembly, typeof(Assert).Assembly);
            return ProjectConversion.ConvertTextAsync<TLanguageConversion>(sourceFileText, new TextConversionOptions(xUnitReferences));
        });

        var runnableTestsInTarget = new AsyncLazy<Dictionary<string, NamedTest>>(async () => GetConvertedNamedFacts<TTargetCompiler>(runnableTestsInSource,
            await conversionResultAsync.GetValueAsync()));

        return runnableTestsInSource.Select(sourceFact =>
            new NamedTest(sourceFact.Name, async () =>
            {
                try
                {
                    await sourceFact.Execute();
                }
                catch (TargetInvocationException ex)
                {
                    throw new XunitException(
                        $"Source test failed, ensure the source is correct for \"{sourceFact.Name}\": {(ex.InnerException ?? ex)}");
                }

                try {
                    var test = await runnableTestsInTarget.GetValueAsync();
                    await test[sourceFact.Name].Execute();
                }
                catch (TargetInvocationException ex) {
                    var conversionResult = await conversionResultAsync.GetValueAsync();
                    throw new XunitException(
                        $"Converted test failed, the conversion is incorrect for \"{sourceFact.Name}\": {(ex.InnerException ?? ex)}\r\nConverted Code: {conversionResult.ConvertedCode ?? conversionResult.GetExceptionsAsString()}");
                }
            })
        );
    }

    private static Dictionary<string, NamedTest> GetConvertedNamedFacts<TTargetCompiler>(List<NamedTest> runnableTestsInSource, ConversionResult convertedText)
        where TTargetCompiler : ICompiler, new()
    {
        // A failed simplification leaves every cast and qualified name in place, which runs, but isn't the output being tested
        Assert.Empty(convertedText.Exceptions);
        string code = convertedText.ConvertedCode;
        var targetCompiler = new TTargetCompiler();
        var compiledTarget = targetCompiler.AssemblyFromCode(targetCompiler.CreateTree(code), AdditionalReferences);
        var runnableTestsInTarget = XUnitFactDiscoverer.GetNamedFacts(compiledTarget).ToDictionary(f => f.Name);

        Assert.Equal(runnableTestsInSource.Select(f => f.Name), runnableTestsInTarget.Keys);
        return runnableTestsInTarget;
    }

    private static Assembly[] AdditionalReferences =>
        new[] {typeof(Assert).Assembly, typeof(FactAttribute).Assembly};
}