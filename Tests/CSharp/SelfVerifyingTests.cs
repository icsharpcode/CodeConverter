using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ICSharpCode.CodeConverter.CSharp;
using ICSharpCode.CodeConverter.Common;
using ICSharpCode.CodeConverter.Tests.TestRunners;
using Microsoft.CodeAnalysis;
using Xunit;

namespace ICSharpCode.CodeConverter.Tests.CSharp;

/// <summary>
/// Run pairs of xUnit tests in converted code before and after conversion
/// to verify code conversion did not break the tests.
/// </summary>
public class SelfVerifyingTests
{
    [Theory, MemberData(nameof(GetVisualBasicToCSharpTestData))]
    public async Task VisualBasicToCSharpAsync(NamedTest verifyConvertedTestPasses)
    {
        await verifyConvertedTestPasses.Execute();
    }

    [Theory, MemberData(nameof(GetVisualBasicToCSharpPreferNoBracesTestData))]
    public async Task VisualBasicToCSharpPreferNoBracesAsync(NamedTest verifyConvertedTestPasses)
    {
        await verifyConvertedTestPasses.Execute();
    }

    [Theory, MemberData(nameof(GetVisualBasicToCSharpPreferNoBracesGuardOnlyTestData))]
    public async Task VisualBasicToCSharpPreferNoBracesGuardOnlyAsync(NamedTest verifyConvertedTestPasses)
    {
        await verifyConvertedTestPasses.Execute();
    }

    /// <summary>
    /// Compile VB.NET source, convert it to C#, compile the conversion
    /// and return actions which run each corresponding pair of tests.
    /// </summary>
    public static IEnumerable<object[]> GetVisualBasicToCSharpTestData()
    {
        var testFiles = Directory.GetFiles(Path.Combine(TestConstants.GetTestDataDirectory(), "SelfVerifyingTests/VBToCS"), "*.vb");
        return testFiles.SelectMany(SelfVerifyingTestFactory.GetSelfVerifyingFacts<VisualBasicCompiler, OverflowCheckedCSharpCompiler, VBToCSConversion>)
            .Select(et => new object[] {et})
            .ToArray();
    }

    /// <summary>
    /// The user's "Prefer braces: No" code style lets the simplifier remove braces, so check that doesn't change which if an else binds to.
    /// </summary>
    public static IEnumerable<object[]> GetVisualBasicToCSharpPreferNoBracesTestData() =>
        GetIfElseBindingTestData<VBToCSPreferNoBracesConversion>();

    /// <inheritdoc cref="GetVisualBasicToCSharpPreferNoBracesTestData"/>
    public static IEnumerable<object[]> GetVisualBasicToCSharpPreferNoBracesGuardOnlyTestData() =>
        GetIfElseBindingTestData<VBToCSPreferNoBracesGuardOnlyConversion>();

    private static IEnumerable<object[]> GetIfElseBindingTestData<TConversion>() where TConversion : ILanguageConversion, new()
    {
        var testFile = Path.Combine(TestConstants.GetTestDataDirectory(), "SelfVerifyingTests/VBToCS/IfElseBindingTests.vb");
        return SelfVerifyingTestFactory.GetSelfVerifyingFacts<VisualBasicCompiler, OverflowCheckedCSharpCompiler, TConversion>(testFile)
            .Select(et => new object[] {et})
            .ToArray();
    }

    /// <summary>
    /// Compiles with the overflow checks a converted project has by default
    /// </summary>
    private class OverflowCheckedCSharpCompiler : ICompiler
    {
        private readonly CSharpCompiler _compiler = new();

        public SyntaxTree CreateTree(string text) => _compiler.CreateTree(text);

        public Microsoft.CodeAnalysis.Compilation CreateCompilationFromTree(SyntaxTree tree, IEnumerable<MetadataReference> references) =>
            _compiler.CreateCompilationFromTree(tree, references).WithOptions(CSharpCompiler.CreateCompilationOptions().WithOverflowChecks(true));
    }
}
