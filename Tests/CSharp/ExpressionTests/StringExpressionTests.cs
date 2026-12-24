using System.Threading.Tasks;
using ICSharpCode.CodeConverter.Common;
using ICSharpCode.CodeConverter.CSharp;
using ICSharpCode.CodeConverter.Tests.Compilation;
using ICSharpCode.CodeConverter.Tests.TestRunners;
using Xunit;

namespace ICSharpCode.CodeConverter.Tests.CSharp.ExpressionTests;

public class StringExpressionTests : ConverterTestBase
{
    [Fact]
    public async Task NewlineOnlyStringAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            "Class TestClass\r\n    Private Sub TestMethod()\r\n" +
            "        Dim tmp = \"\r\n\"\r\n    End Sub\r\nEnd Class", @"
internal partial class TestClass
{
    private void TestMethod()
    {
        string tmp = ""\r\n"";
    }
}");
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    [InlineData("\r")]
    [InlineData("\r\n\r\n")]
    [InlineData("first\nsecond")]
    [InlineData("first\rsecond")]
    [InlineData("quote \" and backslash \\\nend")]
    [InlineData("quote \" and backslash \\\r\nend")]
    [InlineData("")]
    [InlineData("plain \"quoted\" text")]
    [InlineData(@"C:\new\folder")]
    public async Task StringLiteralPreservesValueAsync(string value)
    {
        var source = "Public Class C\r\n    Public Const Value As String = \"" +
                     value.Replace("\"", "\"\"") + "\"\r\nEnd Class";
        var converted = await ConvertAsync<VBToCSConversion>(source);
        var compiler = new CSharpCompiler();
        var assembly = compiler.AssemblyFromCode(compiler.CreateTree(converted));
        Assert.Equal(value, assembly.GetType("C").GetField("Value").GetRawConstantValue());
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    [InlineData("\r")]
    [InlineData("\r\n\r\n")]
    [InlineData("\"{braces}\\\n")]
    public async Task InterpolatedMultilineStringPreservesValueAsync(string value)
    {
        var source = "Public Class C\r\n    Public Shared Function GetValue() As String\r\n" +
                     "        Dim v1 = 1\r\n        Dim v2 = 2\r\n" +
                     "        Return $\"What's up with {v1}" +
                     value.Replace("\"", "\"\"").Replace("{", "{{").Replace("}", "}}") +
                     "{v2}\"\r\n    End Function\r\nEnd Class";
        var converted = await ConvertAsync<VBToCSConversion>(source);
        var compiler = new CSharpCompiler();
        var assembly = compiler.AssemblyFromCode(compiler.CreateTree(converted));
        Assert.Equal("What's up with 1" + value + "2", assembly.GetType("C").GetMethod("GetValue").Invoke(null, null));
    }

    [Fact]
    public async Task MultilineStringAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod()
        Dim x = ""Hello\ All strings in VB are verbatim """" < that's just a single escaped quote
World!""
        Dim y = $""Hello\ All strings in VB are verbatim """" < that's just a single escaped quote
World!""
    End Sub
End Class", @"
internal partial class TestClass
{
    private void TestMethod()
    {
        string x = @""Hello\ All strings in VB are verbatim """" < that's just a single escaped quote
World!"";
        string y = $@""Hello\ All strings in VB are verbatim """" < that's just a single escaped quote
World!"";
    }
}");
    }

    [Fact]
    public async Task QuoteCharacterAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Public Class C
    Public Sub s
        Dim x As String = Chr(34)
        x = Chr(92)
    End Sub
End Class", @"
public partial class C
{
    public void s()
    {
        string x = ""\"""";
        x = @""\"";
    }
}");
    }

    [Fact]
    public async Task QuotesAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Shared Function GetTextFeedInput(pStream As String, pTitle As String, pText As String) As String
        Return ""{"" & AccessKey() & "",""""streamName"""": """""" & pStream & """""",""""point"""": ["" & GetTitleTextPair(pTitle, pText) & ""]}""
    End Function

    Shared Function AccessKey() As String
        Return """"""accessKey"""": """"8iaiHNZpNbBkYHHGbMNiHhAp4uPPyQke""""""
    End Function

    Shared Function GetNameValuePair(pName As String, pValue As Integer) As String
        Return (""{""""name"""": """""" & pName & """""", """"value"""": """""" & pValue & """"""}"")
    End Function

    Shared Function GetNameValuePair(pName As String, pValue As String) As String
        Return (""{""""name"""": """""" & pName & """""", """"value"""": """""" & pValue & """"""}"")
    End Function

    Shared Function GetTitleTextPair(pName As String, pValue As String) As String
        Return (""{""""title"""": """""" & pName & """""", """"msg"""": """""" & pValue & """"""}"")
    End Function
    Shared Function GetDeltaPoint(pDelta As Integer) As String
        Return (""{""""delta"""": """""" & pDelta & """"""}"")
    End Function
End Class", @"
internal partial class TestClass
{
    public static string GetTextFeedInput(string pStream, string pTitle, string pText)
    {
        return ""{"" + AccessKey() + "",\""streamName\"": \"""" + pStream + ""\"",\""point\"": ["" + GetTitleTextPair(pTitle, pText) + ""]}"";
    }

    public static string AccessKey()
    {
        return ""\""accessKey\"": \""8iaiHNZpNbBkYHHGbMNiHhAp4uPPyQke\"""";
    }

    public static string GetNameValuePair(string pName, int pValue)
    {
        return ""{\""name\"": \"""" + pName + ""\"", \""value\"": \"""" + pValue + ""\""}"";
    }

    public static string GetNameValuePair(string pName, string pValue)
    {
        return ""{\""name\"": \"""" + pName + ""\"", \""value\"": \"""" + pValue + ""\""}"";
    }

    public static string GetTitleTextPair(string pName, string pValue)
    {
        return ""{\""title\"": \"""" + pName + ""\"", \""msg\"": \"""" + pValue + ""\""}"";
    }
    public static string GetDeltaPoint(int pDelta)
    {
        return ""{\""delta\"": \"""" + pDelta + ""\""}"";
    }
}");
    }

    [Fact]
    public async Task StringCompareAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Public Class Class1
    Sub Foo()
        Dim s1 As String = Nothing
        Dim s2 As String = """"
        If s1 <> s2 Then
            Throw New Exception()
        End If
        If s1 = ""something"" Then
            Throw New Exception()
        End If
        If ""something"" = s1 Then
            Throw New Exception()
        End If
        If s1 = Nothing Then
            '
        End If
        If s1 = """" Then
            '
        End If
    End Sub
End Class", @"using System;

public partial class Class1
{
    public void Foo()
    {
        string s1 = null;
        string s2 = """";
        if ((s1 ?? """") != (s2 ?? """"))
        {
            throw new Exception();
        }
        if (s1 == ""something"")
        {
            throw new Exception();
        }
        if (""something"" == s1)
        {
            throw new Exception();
        }
        if (string.IsNullOrEmpty(s1))
        {
            // 
        }
        if (string.IsNullOrEmpty(s1))
        {
            // 
        }
    }
}");
    }

    [Fact]
    public async Task StringCompareTextAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Option Compare Text
Public Class Class1
    Sub Foo()
        Dim s1 As String = Nothing
        Dim s2 As String = """"
        If s1 <> s2 Then
            Throw New Exception()
        End If
        If s1 = ""something"" Then
            Throw New Exception()
        End If
        If ""something"" = s1 Then
            Throw New Exception()
        End If
        If s1 = Nothing Then
            '
        End If
        If s1 = """" Then
            '
        End If
    End Sub
End Class", @"using System;
using System.Globalization;

public partial class Class1
{
    public void Foo()
    {
        string s1 = null;
        string s2 = """";
        if (CultureInfo.CurrentCulture.CompareInfo.Compare(s1 ?? """", s2 ?? """", CompareOptions.IgnoreCase | CompareOptions.IgnoreKanaType | CompareOptions.IgnoreWidth) != 0)
        {
            throw new Exception();
        }
        if (CultureInfo.CurrentCulture.CompareInfo.Compare(s1, ""something"", CompareOptions.IgnoreCase | CompareOptions.IgnoreKanaType | CompareOptions.IgnoreWidth) == 0)
        {
            throw new Exception();
        }
        if (CultureInfo.CurrentCulture.CompareInfo.Compare(""something"", s1, CompareOptions.IgnoreCase | CompareOptions.IgnoreKanaType | CompareOptions.IgnoreWidth) == 0)
        {
            throw new Exception();
        }
        if (CultureInfo.CurrentCulture.CompareInfo.Compare(s1 ?? """", """", CompareOptions.IgnoreCase | CompareOptions.IgnoreKanaType | CompareOptions.IgnoreWidth) == 0)
        {
            // 
        }
        if (CultureInfo.CurrentCulture.CompareInfo.Compare(s1 ?? """", """", CompareOptions.IgnoreCase | CompareOptions.IgnoreKanaType | CompareOptions.IgnoreWidth) == 0)
        {
            // 
        }
    }
}");
    }

    [Fact]
    public async Task StringCompareDefaultInstrAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Imports Microsoft.VisualBasic

Class Issue655
    Dim s1 = InStr(1, ""obj"", ""object '"")
    Dim s2 = InStrRev(1, ""obj"", ""object '"")
    Dim s3 = Replace(1, ""obj"", ""object '"")
    Dim s4 = Split(1, ""obj"", ""object '"")
    Dim s5 = Filter(New String() { 1, 2}, ""obj"")
    Dim s6 = StrComp(1, ""obj"")
    Dim s7 = OtherFunction()
    
    Function OtherFunction(Optional c As CompareMethod = CompareMethod.Binary) As Boolean
        Return c = CompareMethod.Binary
    End Function
End Class", 
            @"using Microsoft.VisualBasic; // Install-Package Microsoft.VisualBasic
using Microsoft.VisualBasic.CompilerServices; // Install-Package Microsoft.VisualBasic

internal partial class Issue655
{
    private object s1 = Strings.InStr(1, ""obj"", ""object '"");
    private object s2 = Strings.InStrRev(1.ToString(), ""obj"", Conversions.ToInteger(""object '""));
    private object s3 = Strings.Replace(1.ToString(), ""obj"", ""object '"");
    private object s4 = Strings.Split(1.ToString(), ""obj"", Conversions.ToInteger(""object '""));
    private object s5 = Strings.Filter(new string[] { 1.ToString(), 2.ToString() }, ""obj"");
    private object s6 = Strings.StrComp(1.ToString(), ""obj"");
    private object s7;

    public Issue655()
    {
        s7 = OtherFunction();
    }

    public bool OtherFunction(CompareMethod c = CompareMethod.Binary)
    {
        return c == CompareMethod.Binary;
    }
}");
    }

    [Fact]
    public async Task StringCompareTextInstrAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Option Compare Text ' Comment omitted since line has no conversion
Imports Microsoft.VisualBasic

Class Issue655
    Dim s1 = InStr(1, ""obj"", ""object '"")
    Dim s2 = InStrRev(1, ""obj"", ""object '"")
    Dim s3 = Replace(1, ""obj"", ""object '"")
    Dim s4 = Split(1, ""obj"", ""object '"")
    Dim s5 = Filter(New String() { 1, 2}, ""obj"")
    Dim s6 = StrComp(1, ""obj"")
    Dim s7 = OtherFunction()
    
    Function OtherFunction(Optional c As CompareMethod = CompareMethod.Binary) As Boolean
        Return c = CompareMethod.Binary
    End Function
End Class", 
            @"using Microsoft.VisualBasic; // Install-Package Microsoft.VisualBasic
using Microsoft.VisualBasic.CompilerServices; // Install-Package Microsoft.VisualBasic

internal partial class Issue655
{
    private object s1 = Strings.InStr(1, ""obj"", ""object '"", Compare: CompareMethod.Text);
    private object s2 = Strings.InStrRev(1.ToString(), ""obj"", Conversions.ToInteger(""object '""), Compare: CompareMethod.Text);
    private object s3 = Strings.Replace(1.ToString(), ""obj"", ""object '"", Compare: CompareMethod.Text);
    private object s4 = Strings.Split(1.ToString(), ""obj"", Conversions.ToInteger(""object '""), Compare: CompareMethod.Text);
    private object s5 = Strings.Filter(new string[] { 1.ToString(), 2.ToString() }, ""obj"");
    private object s6 = Strings.StrComp(1.ToString(), ""obj"", Compare: CompareMethod.Text);
    private object s7;

    public Issue655()
    {
        s7 = OtherFunction();
    }

    public bool OtherFunction(CompareMethod c = CompareMethod.Binary)
    {
        return c == CompareMethod.Binary;
    }
}");
    }

    [Fact]
    public async Task StringConcatPrecedenceAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Public Class Class1
    Sub Foo()
        Dim x = ""x "" & 5 - 4 & "" y""
    End Sub
End Class", @"
public partial class Class1
{
    public void Foo()
    {
        string x = ""x "" + (5 - 4) + "" y"";
    }
}");
    }

    [Fact]
    public async Task StringConcatenationAssignmentAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod()
        Dim str = ""Hello, ""
        str &= ""World""
    End Sub
End Class", @"
internal partial class TestClass
{
    private void TestMethod()
    {
        string str = ""Hello, "";
        str += ""World"";
    }
}");
    }

    [Fact]
    public async Task StringInterpolationWithConditionalOperatorAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Public Function GetString(yourBoolean as Boolean) As String
    Return $""You {if (yourBoolean, ""do"", ""do not"")} have a true value""
End Function",
            @"public string GetString(bool yourBoolean)
{
    return $""You {(yourBoolean ? ""do"" : ""do not"")} have a true value"";
}");
    }

    [Fact]
    public async Task StringInterpolationWithDoubleQuotesAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Imports System

Namespace Global.InnerNamespace
    Public Class Test
        Public Function StringInter(t As String, dt As DateTime) As String
            Dim a = $""pre{t} t""
            Dim b = $""pre{t} """" t""
            Dim c = $""pre{t} """"\ t""
            Dim d = $""pre{t & """"""""} """" t""
            Dim e = $""pre{t & """"""""} """"\ t""
            Dim f = $""pre{{escapedBraces}}{dt,4:hh}""
            Return a & b & c & d & e & f
        End Function
    End Class
End Namespace",
            @"using System;

namespace InnerNamespace
{
    public partial class Test
    {
        public string StringInter(string t, DateTime dt)
        {
            string a = $""pre{t} t"";
            string b = $""pre{t} \"" t"";
            string c = $@""pre{t} """"\ t"";
            string d = $""pre{t + ""\""""} \"" t"";
            string e = $@""pre{t + ""\""""} """"\ t"";
            string f = $""pre{{escapedBraces}}{dt,4:hh}"";
            return a + b + c + d + e + f;
        }
    }
}");
    }

    [Fact]
    public async Task StringInterpolationWithDateFormatAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Imports System

Namespace Global.InnerNamespace
    Public Class Test
           public function InterStringDateFormat(dt As DateTime) As String
            Dim a As String = $""Soak: {dt: d\.h\:mm\:ss\.f}""
            return a 
            End function
    End Class
End Namespace",
            @"using System;

namespace InnerNamespace
{
    public partial class Test
    {
        public string InterStringDateFormat(DateTime dt)
        {
            string a = $""Soak: {dt: d\\.h\\:mm\\:ss\\.f}"";
            return a;
        }
    }
}");
    }
    [Fact]
    public async Task NoConversionRequiredWithinConcatenationAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Public Class Issue508
    Sub Foo()
        Dim x = ""x"" & 4 & ""y""
    End Sub
End Class",
            @"
public partial class Issue508
{
    public void Foo()
    {
        string x = ""x"" + 4 + ""y"";
    }
}");
    }

    [Fact]
    public async Task EmptyStringCoalesceSkippedForLiteralComparisonAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Public Class VisualBasicClass

    Sub Foo()
        Dim x = """"
        Dim y = x = ""something""
    End Sub

End Class",
            @"
public partial class VisualBasicClass
{

    public void Foo()
    {
        string x = """";
        bool y = x == ""something"";
    }

}");
    }

    [Fact]
    public async Task Issue396ComparisonOperatorForStringsAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Public Class Issue396ComparisonOperatorForStringsAsync
    Private str = 1.ToString()
    Private b = str > """"
End Class",
            @"using Microsoft.VisualBasic.CompilerServices; // Install-Package Microsoft.VisualBasic

public partial class Issue396ComparisonOperatorForStringsAsync
{
    private object str = 1.ToString();
    private object b;

    public Issue396ComparisonOperatorForStringsAsync()
    {
        b = Operators.ConditionalCompareObjectGreater(str, """", false);
    }
}");
    }

    [Fact]
    public async Task Issue590EnumConvertsToNumericStringAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Public Class EnumTests
    Private Enum RankEnum As SByte
        First = 1
        Second = 2
    End Enum

    Public Sub TestEnumConcat()
        Console.Write(RankEnum.First & RankEnum.Second)
    End Sub
End Class",
            @"using System;

public partial class EnumTests
{
    private enum RankEnum : sbyte
    {
        First = 1,
        Second = 2
    }

    public void TestEnumConcat()
    {
        Console.Write(((sbyte)RankEnum.First).ToString() + ((sbyte)RankEnum.Second).ToString());
    }
}");
    }

    [Fact]
    public async Task Issue806DateTimeConvertsToStringWithinConcatenationAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Public Class Issue806
    Sub Foo()
        Dim x = #2022-01-01# & "" 15:00""
    End Sub
End Class",
            @"using System;
using Microsoft.VisualBasic.CompilerServices; // Install-Package Microsoft.VisualBasic

public partial class Issue806
{
    public void Foo()
    {
        string x = Conversions.ToString(DateTime.Parse(""2022-01-01"")) + "" 15:00"";
    }
}");
    }

    [Fact]
    public async Task CharEqualityEmptyStringAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod()
        Dim testChar As Char = Nothing
        Dim testResult = testChar = """"
        Dim testResult2 = """" = testChar
        Dim testResult3 = testChar <> """"
    End Sub
End Class", @"
internal partial class TestClass
{
    private void TestMethod()
    {
        char testChar = default;
        bool testResult = testChar == char.MinValue;
        bool testResult2 = testChar == char.MinValue;
        bool testResult3 = testChar != char.MinValue;
    }
}");
    }

    [Fact]
    public async Task CharEqualityInConditionAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Function IsEmpty(c As Char) As Boolean
        If c = """" Then
            Return True
        End If
        Return False
    End Function
End Class", @"
internal partial class TestClass
{
    private bool IsEmpty(char c)
    {
        if (c == char.MinValue)
        {
            return true;
        }
        return false;
    }
}");
    }

    [Fact]
    public async Task CharEqualityNonEmptyStringAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Imports System.Threading.Tasks

Class TestClass
    Private Sub TestMethod(text As String, other As String)
        For Each c As Char In text
            Dim isComma = c = "",""
            Dim isNotQuote = """""""" <> c
            Dim isLongText = c = ""ab""
            Dim isOther = c = other
            Dim isFirst = text = c
            Dim isDash = text = ""-""c
            Dim isUnset = c = Nothing
        Next
    End Sub

    Private Async Function StartsWithAsync(first As Task(Of Char), other As String) As Task(Of Boolean)
        Return Await first = other
    End Function
End Class", @"using System.Threading.Tasks;

internal partial class TestClass
{
    private void TestMethod(string text, string other)
    {
        foreach (char c in text)
        {
            bool isComma = c == ',';
            bool isNotQuote = '""' != c;
            bool isLongText = c.ToString() == ""ab"";
            bool isOther = c.ToString() == other;
            bool isFirst = text == c.ToString();
            bool isDash = text == '-'.ToString();
            bool isUnset = c == default(char);
        }
    }

    private async Task<bool> StartsWithAsync(Task<char> first, string other)
    {
        return (await first).ToString() == other;
    }
}");
    }

    [Fact]
    public async Task CharEqualityCompareTextAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Option Compare Text
Class TestClass
    Private Sub TestMethod(c As Char, text As String)
        If c = ""x"" OrElse text <> c Then Throw New Exception()
    End Sub
End Class", @"using System;
using Microsoft.VisualBasic.CompilerServices; // Install-Package Microsoft.VisualBasic

internal partial class TestClass
{
    private void TestMethod(char c, string text)
    {
        if (Operators.CompareString(c.ToString(), ""x"", true) == 0 || Operators.CompareString(text, c.ToString(), true) != 0)
            throw new Exception();
    }
}");
    }
}