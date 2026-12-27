using System.Linq;
using System.Xml.Linq;
using System;
using ICSharpCode.CodeConverter.Common;
using ICSharpCode.CodeConverter.CSharp;
using Xunit;

namespace ICSharpCode.CodeConverter.Tests.LanguageAgnostic;

public class ProjectFileTextEditorTests
{
    [Fact]
    public void TogglesExistingValue()
    {
        var convertedProjFile = WithUpdatedDefaultItemExcludes(
            @"<Project>
  <PropertyGroup>
    <TargetFramework>netcoreapp2.2</TargetFramework>
    <DefaultItemExcludes>$(DefaultItemExcludes);$(SpaRoot)node_modules\**;$(ProjectDir)**\*.cs</DefaultItemExcludes>
    <TypeScriptCompileBlocked>true</TypeScriptCompileBlocked>
  </PropertyGroup>
</Project>", "cs", "vb");

        Assert.Equal(Utils.HomogenizeEol(@"<Project>
  <PropertyGroup>
    <TargetFramework>netcoreapp2.2</TargetFramework>
    <DefaultItemExcludes>$(DefaultItemExcludes);$(SpaRoot)node_modules\**;$(ProjectDir)**\*.vb</DefaultItemExcludes>
    <TypeScriptCompileBlocked>true</TypeScriptCompileBlocked>
  </PropertyGroup>
</Project>"),
            Utils.HomogenizeEol(convertedProjFile));
    }

    [Fact]
    public void InsertsIfNotPresent()
    {
        var convertedProjFile = WithUpdatedDefaultItemExcludes(
            @"<Project>
  <PropertyGroup>
    <TargetFramework>netcoreapp2.2</TargetFramework>
  </PropertyGroup>
  <PropertyGroup>
    <TypeScriptCompileBlocked>true</TypeScriptCompileBlocked>
  </PropertyGroup>
</Project>", "cs", "vb");

        Assert.Equal(Utils.HomogenizeEol(@"<Project>
  <PropertyGroup>
    <TargetFramework>netcoreapp2.2</TargetFramework>
    <DefaultItemExcludes>$(DefaultItemExcludes);$(ProjectDir)**\*.vb</DefaultItemExcludes>
  </PropertyGroup>
  <PropertyGroup>
    <TypeScriptCompileBlocked>true</TypeScriptCompileBlocked>
  </PropertyGroup>
</Project>"),
            Utils.HomogenizeEol(convertedProjFile));
    }

    [Fact]
    public void EmptyDocumentationFileStaysEmptyInCSharp()
    {
        var convertedProjFile = new VBToCSConversion().PostTransformProjectFile(@"<Project>
  <PropertyGroup>
    <LangVersion>latest</LangVersion>
    <OutputPath>bin\</OutputPath>
    <DocumentationFile />
  </PropertyGroup>
</Project>");

        Assert.Contains("<DocumentationFile />", convertedProjFile);
    }

    [Theory]
    [InlineData("<PropertyGroup />", "true")]
    [InlineData("<PropertyGroup><RemoveIntegerChecks>True</RemoveIntegerChecks></PropertyGroup>", "false")]
    [InlineData("<PropertyGroup><RemoveIntegerChecks>false</RemoveIntegerChecks></PropertyGroup>", "true")]
    [InlineData("<PropertyGroup /><PropertyGroup Condition=\"'$(Configuration)' == 'Release'\"><RemoveIntegerChecks>true</RemoveIntegerChecks></PropertyGroup>", "true, false if '$(Configuration)' == 'Release'")]
    [InlineData("<PropertyGroup Condition=\"'$(Configuration)' == 'Release'\"><RemoveIntegerChecks>true</RemoveIntegerChecks></PropertyGroup>", "true, false if '$(Configuration)' == 'Release'")]
    [InlineData("<PropertyGroup><RemoveIntegerChecks Condition=\"'$(Configuration)' == 'Release'\">true</RemoveIntegerChecks></PropertyGroup>", "true, false if '$(Configuration)' == 'Release'")]
    public void IntegerOverflowChecksMatchVisualBasic(string vbProperties, string expectedChecks)
    {
        var convertedProjFile = new VBToCSConversion().PostTransformProjectFile(
            $"<Project>{vbProperties}<PropertyGroup><LangVersion>latest</LangVersion></PropertyGroup></Project>");

        // MSBuild uses the last value whose condition is met
        var checks = XDocument.Parse(convertedProjFile).Descendants("CheckForOverflowUnderflow")
            .Select(e => e.Value + ((e.Attribute("Condition") ?? e.Parent.Attribute("Condition")) is { } condition ? " if " + condition.Value : ""));
        Assert.Equal(expectedChecks, string.Join(", ", checks));
    }

    private static string WithUpdatedDefaultItemExcludes(string inputProjFile, string extensionNotToExclude, string extensionToExclude)
    {
        var xmlDoc = XDocument.Parse(inputProjFile);
        XNamespace xmlNs = xmlDoc.Root.GetDefaultNamespace();

        ProjectFileTextEditor.WithUpdatedDefaultItemExcludes(xmlDoc, xmlNs, extensionNotToExclude, extensionToExclude);

        return xmlDoc.Declaration != null ? xmlDoc.Declaration + Environment.NewLine + xmlDoc : xmlDoc.ToString();
    }
}