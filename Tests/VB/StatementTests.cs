using System.Linq;
using System.Threading.Tasks;
using ICSharpCode.CodeConverter.Tests.TestRunners;
using ICSharpCode.CodeConverter.VB;
using Xunit;

namespace ICSharpCode.CodeConverter.Tests.VB;

public class StatementTests : ConverterTestBase
{
    [Fact]
    public async Task EmptyStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        if (true) ;
        while (true) ;
        for (;;) ;
        do ; while (true);
        ;
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        If True Then
        End If
        While True
        End While
        While True
        End While
        Do
        Loop While True
    End Sub
End Class");
    }

    [Fact]
    public async Task ForConvertedToWhile_BreakAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    void TestMethod() {
        for (;;)
            break;
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        While True
            Exit While
        End While
    End Sub
End Class");
    }

    [Fact]
    public async Task ForConvertedToWhile_BreakContinueAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    void TestMethod(int arg) {
        for (;;) //Becomes while loop
        {
            if (arg == 3) break;
            switch (arg)
            {
                case 1:
                    break; //From switch
                case 2:
                    break; //From switch
                default:
                    continue; // Outer while loop
            }
            for (var i = 0; i < arg; i++) // Becomes For Next loop
            {
                if (arg != 1) break; // From inner for loop
                continue; // Inner for loop
            }
            continue; // Outer while loop
        }
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(arg As Integer)
        While True 'Becomes while loop
            If arg = 3 Then Exit While
            Select Case arg
                Case 1 'From switch
                Case 2 'From switch
                Case Else
                    Continue While ' Outer while loop
            End Select
            For i = 0 To arg - 1 ' Becomes For Next loop
                If arg <> 1 Then Exit For ' From inner for loop
                Continue For ' Inner for loop
            Next
            Continue While ' Outer while loop
        End While
    End Sub
End Class");
    }

    [Fact]
    public async Task AssignmentStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int b;
        b = 0;
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b As Integer
        b = 0
    End Sub
End Class");
    }

    [Fact]
    public async Task AssignmentStatementInDeclarationAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int b = 0;
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b = 0
    End Sub
End Class");
    }

    [Fact]
    public async Task AssignmentStatementInVarDeclarationAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        var b = 0;
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b = 0
    End Sub
End Class");
    }

    [Fact]
    public async Task ObjectInitializationStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        string b;
        b = new string(""test"");
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b As String
        b = New String(""test"")
    End Sub
End Class");
    }

    [Fact]
    public async Task ObjectInitializationStatementInDeclarationAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        string b = new string(""test"");
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b As String = New String(""test"")
    End Sub
End Class");
    }

    [Fact]
    public async Task ObjectInitializationStatementInVarDeclarationAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        var b = new string(""test"");
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b = New String(""test"")
    End Sub
End Class");
    }

    [Fact]
    public async Task ArrayDeclarationStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int[] b;
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b As Integer()
    End Sub
End Class");
    }

    [Fact]
    public async Task ArrayInitializationStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int[] b = { 1, 2, 3 };
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b = {1, 2, 3}
    End Sub
End Class");
    }

    [Fact]
    public async Task ArrayInitializationStatementInVarDeclarationAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        var b = new int[] { 1, 2, 3 };
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b = New Integer() {1, 2, 3}
    End Sub
End Class");
    }

    [Fact]
    public async Task ArrayInitializationStatementWithTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int[] b = new int[] { 1, 2, 3 };
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b = New Integer() {1, 2, 3}
    End Sub
End Class");
    }

    [Fact]
    public async Task ArrayInitializationStatementWithLengthAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int[] b = new int[3] { 1, 2, 3 };
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b = New Integer(2) {1, 2, 3}
    End Sub
End Class");
    }

    [Fact]
    public async Task MultidimensionalArrayDeclarationStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int[,] b;
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b As Integer(,)
    End Sub
End Class");
    }

    [Fact]
    public async Task MultidimensionalArrayInitializationStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int[,] b = {
            {1, 2},
            {3, 4}
        };
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b = {
            {1, 2},
                    {3, 4}}
    End Sub
End Class");
    }

    [Fact]
    public async Task MultidimensionalArrayInitializationStatementWithTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int[,] b = new int[,] {
            {1, 2},
            {3, 4}
        };
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b = New Integer(,) {
            {1, 2},
                    {3, 4}}
    End Sub
End Class");
    }

    [Fact]
    public async Task MultidimensionalArrayInitializationStatementWithLengthsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int[,] b = new int[2, 2] {
            {1, 2},
            {3, 4}
        }
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b = New Integer(1, 1) {
            {1, 2},
                        {3, 4}}
    End Sub
End Class

1 source compilation errors:
CS1002: ; expected");
    }

    [Fact]
    public async Task JaggedArrayDeclarationStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int[][] b;
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b As Integer()()
    End Sub
End Class");
    }

    [Fact]
    public async Task JaggedArrayInitializationStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int[][] b = { new int[] { 1, 2 }, new int[] { 3, 4 } };
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b = {New Integer() {1, 2}, New Integer() {3, 4}}
    End Sub
End Class");
    }

    [Fact]
    public async Task JaggedArrayInitializationStatementWithTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int[][] b = new int[][] { new int[] { 1, 2 }, new int[] { 3, 4 } };
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b = New Integer()() {New Integer() {1, 2}, New Integer() {3, 4}}
    End Sub
End Class");
    }

    [Fact]
    public async Task JaggedArrayInitializationStatementWithLengthAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int[][] b = new int[2][] { new int[] { 1, 2 }, new int[] { 3, 4 } };
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b = New Integer(1)() {New Integer() {1, 2}, New Integer() {3, 4}}
    End Sub
End Class");
    }

    [Fact]
    public async Task DeclarationStatementsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class Test {
    void TestMethod()
    {
the_beginning:
        int value = 1;
        const double myPIe = System.Math.PI;
        var text = ""This is my text!"";
        goto the_beginning;
    }
}", @"Friend Class Test
    Private Sub TestMethod()
the_beginning:
        Dim value = 1
        Const myPIe = Math.PI
        Dim text = ""This is my text!""
        GoTo the_beginning
    End Sub
End Class");
    }

    [Fact]
    public async Task IfStatementWithoutBlockAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod (int a)
    {
        int b;
        if (a == 0)
            b = 0;
        else
            b = 3;
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(a As Integer)
        Dim b As Integer
        If a = 0 Then
            b = 0
        Else
            b = 3
        End If
    End Sub
End Class");
    }

    [Fact]
    public async Task IfStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod (int a)
    {
        int b;
        if (a == 0) {
            b = 0;
        } else if (a == 1) {
            b = 1;
        } else if (a == 2 || a == 3) {
            b = 2;
        } else {
            b = 3;
        }
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(a As Integer)
        Dim b As Integer
        If a = 0 Then
            b = 0
        ElseIf a = 1 Then
            b = 1
        ElseIf a = 2 OrElse a = 3 Then
            b = 2
        Else
            b = 3
        End If
    End Sub
End Class");
    }

    [Fact]
    public async Task BlockStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    public static void TestMethod()
    {
        {
            var x = 1;
            Console.WriteLine(x);
        }

        {
            var x = 2;
            Console.WriteLine(x);
        }
    }
}", @"Friend Class TestClass
    Public Shared Sub TestMethod()
        If True Then
            Dim x = 1
            Console.WriteLine(x)
        End If

        If True Then
            Dim x = 2
            Console.WriteLine(x)
        End If
    End Sub
End Class

1 source compilation errors:
CS0103: The name 'Console' does not exist in the current context");
    }

    [Fact]
    public async Task WhileStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int b;
        b = 0;
        while (b == 0)
        {
            if (b == 2)
                continue;
            if (b == 3)
                break;
            b = 1;
        }
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b As Integer
        b = 0
        While b = 0
            If b = 2 Then Continue While
            If b = 3 Then Exit While
            b = 1
        End While
    End Sub
End Class");
    }

    [Fact]
    public async Task UnsafeStatementsWithNoVbEquivalentShowErrorInlineCharacterizationAsync()
    {
        string convertedCode = await ConvertAsync<CSToVBConversion>(@"class TestClass
{
    void TestMethod()
    {
        int b;
        b = 0;
        while (b == 0)
        {
            if (b == 2)
            {
                unsafe
                {
                    int ab = 32;
                    int* p = &ab;
                    Console.WriteLine(""value of ab is {0}"", *p);
                }
            }
            if (b == 3)
                break;
            b = 1;
        }
    }
}");

        Assert.Contains("CONVERSION ERROR", convertedCode);
        Assert.Contains("unsafe", convertedCode);
        Assert.Contains("UnsafeStatementSyntax", convertedCode);
        Assert.Contains("If b = 2 Then", convertedCode);
        Assert.Contains("End If", convertedCode);
    }

    [Fact]
    public async Task ReturnOfUnconvertibleExpressionKeepsConversionErrorAsync()
    {
        // Property patterns aren't supported, so the returned expression fails to convert
        var convertedCode = await ConvertAsync<CSToVBConversion>(@"class Person
{
    public string Name { get; set; }
}

class TestClass
{
    private static bool IsX(Person p)
    {
        // leading comment
        return p is { Name: ""x"" }; // trailing comment
    }
}");

        var lines = convertedCode.Split('\n').Select(l => l.Trim()).ToList();
        var errorStart = lines.FindIndex(l => l.StartsWith("''' Cannot convert IsPatternExpressionSyntax"));
        var returnLine = lines.IndexOf("Return ' trailing comment");
        Assert.True(errorStart >= 0 && returnLine > errorStart, convertedCode);
        Assert.All(lines.Skip(errorStart).Take(returnLine - errorStart), l => Assert.StartsWith("'''", l));
        Assert.Single(lines, l => l.Contains("leading comment"));
        Assert.Single(lines, l => l.Contains("trailing comment"));
    }

    [Fact]
    public async Task DoWhileStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        int b;
        b = 0;
        do
        {
            if (b == 2)
                continue;
            if (b == 3)
                break;
            b = 1;
        }
        while (b == 0);
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b As Integer
        b = 0
        Do
            If b = 2 Then Continue Do
            If b = 3 Then Exit Do
            b = 1
        Loop While b = 0
    End Sub
End Class");
    }

    [Fact]
    public async Task ForEachStatementWithExplicitTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod(int[] values)
    {
        foreach (int val in values)
        {
            if (val == 2)
                continue;
            if (val == 3)
                break;
        }
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(values As Integer())
        For Each val As Integer In values
            If val = 2 Then Continue For
            If val = 3 Then Exit For
        Next
    End Sub
End Class");
    }

    [Fact]
    public async Task ForEachVariableNamedLikeMemberKeepsTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    public string Company { get; set; }
    public static string[] Companies = { ""x"", ""y"" };

    public static string Build()
    {
        string r = """";
        foreach (string company in Companies)
            r += company;
        return r;
    }
}", @"Friend Class TestClass
    Public Property Company As String
    Public Shared Companies As String() = {""x"", ""y""}

    Public Shared Function Build() As String
        Dim r = """"
        For Each company As String In Companies
            r += company
        Next
        Return r
    End Function
End Class");
    }

    [Fact]
    public async Task ForVariableNamedLikeVisualBasicFunctionKeepsTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    int Sum()
    {
        int sum = 0;
        for (int month = 1; month <= 12; month++)
            sum += month;
        return sum;
    }
}", @"Friend Class TestClass
    Private Function Sum() As Integer
        Dim lSum = 0
        For month As Integer = 1 To 12
            lSum += month
        Next
        Return lSum
    End Function
End Class");
    }

    [Fact]
    public async Task ForVariableNamedLikeFieldDoesNotBindToFieldAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    int i;

    void AddItems()
    {
        for (int i = 0; i < 3; i++)
            AddItem();
    }

    void AddItem()
    {
        i++;
    }
}", @"Friend Class TestClass
    Private i As Integer

    Private Sub AddItems()
        For i As Integer = 0 To 2
            AddItem()
        Next
    End Sub

    Private Sub AddItem()
        i += 1
    End Sub
End Class");
    }

    [Fact]
    public async Task LocalNamedLikeItsTypeKeepsTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class Icon
{
    public static Icon FromHandle(int h) { return new Icon(); }
}

class TestClass
{
    Icon Create()
    {
        Icon icon = Icon.FromHandle(1);
        return icon;
    }
}", @"Friend Class Icon
    Public Shared Function FromHandle(h As Integer) As Icon
        Return New Icon()
    End Function
End Class

Friend Class TestClass
    Private Function Create() As Icon
        Dim icon As Icon = Icon.FromHandle(1)
        Return icon
    End Function
End Class");
    }

    [Fact]
    public async Task UsingVariableNamedLikeItsTypeKeepsTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class Resource : System.IDisposable
{
    public static Resource Open() { return new Resource(); }
    public void Dispose() { }
}

class TestClass
{
    void Use()
    {
        using (Resource resource = Resource.Open())
        {
        }
    }
}", @"Friend Class Resource
    Implements IDisposable
    Public Shared Function Open() As Resource
        Return New Resource()
    End Function
    Public Sub Dispose() Implements IDisposable.Dispose
    End Sub
End Class

Friend Class TestClass
    Private Sub Use()
        Using resource As Resource = Resource.Open()
        End Using
    End Sub
End Class");
    }

    [Fact]
    public async Task VarLoopVariablesNamedLikeMembersKeepTheInferredTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    int i;
    public string Company { get; set; }

    int Sum(string[] companies)
    {
        int sum = 0;
        foreach (var month in new[] { 1, 2 })
            sum += month;
        for (var i = 0; i < 3; i++)
            sum += i;
        foreach (var company in companies)
            sum += company.Length;
        return sum;
    }
}", @"Friend Class TestClass
    Private i As Integer
    Public Property Company As String

    Private Function Sum(companies As String()) As Integer
        Dim lSum = 0
        For Each month As Integer In {1, 2}
            lSum += month
        Next
        For i As Integer = 0 To 2
            lSum += i
        Next
        For Each company As String In companies
            lSum += company.Length
        Next
        Return lSum
    End Function
End Class");
    }

    [Fact]
    public async Task VarLocalsNamedLikeTheirTypeKeepTheInferredTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class Resource : System.IDisposable
{
    public static Resource Open() { return new Resource(); }
    public void Dispose() { }
}

class TestClass
{
    void Use()
    {
        var resource = Resource.Open();
        using (var other = Resource.Open())
        {
        }
    }

    void UseAgain()
    {
        using (var resource = Resource.Open())
        {
        }
    }
}", @"Friend Class Resource
    Implements IDisposable
    Public Shared Function Open() As Resource
        Return New Resource()
    End Function
    Public Sub Dispose() Implements IDisposable.Dispose
    End Sub
End Class

Friend Class TestClass
    Private Sub Use()
        Dim resource As Resource = Resource.Open()
        Using other = Resource.Open()
        End Using
    End Sub

    Private Sub UseAgain()
        Using resource As Resource = Resource.Open()
        End Using
    End Sub
End Class");
    }

    [Fact]
    public async Task VarLocalNamedLikeKeywordTypeKeepsTheEscapedTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class Error
{
    public static Error Create() { return new Error(); }
}

class TestClass
{
    void Use()
    {
        var error = Error.Create();
    }
}", @"Friend Class [Error]
    Public Shared Function Create() As [Error]
        Return New [Error]()
    End Function
End Class

Friend Class TestClass
    Private Sub Use()
        Dim [error] As [Error] = [Error].Create()
    End Sub
End Class");
    }

    [Fact]
    public async Task LocalsNamedLikeTheTypeInTheirNameOfKeepTheirTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class Icon
{
}

class TestClass
{
    void Explicit()
    {
        string icon = nameof(Icon);
    }

    void Inferred()
    {
        var icon = nameof(Icon);
    }
}", @"Friend Class Icon
End Class

Friend Class TestClass
    Private Sub Explicit()
        Dim icon As String = NameOf(Icon)
    End Sub

    Private Sub Inferred()
        Dim icon As String = NameOf(Icon)
    End Sub
End Class");
    }

    [Fact]
    public async Task LoopVariableNamedLikeTypeInItsCollectionKeepsTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class Item
{
    public static Item[] All() { return new Item[0]; }
}

class TestClass
{
    void M()
    {
        foreach (Item item in Item.All()) { }
        foreach (var item in Item.All()) { }
    }
}", @"Friend Class Item
    Public Shared Function All() As Item()
        Return New Item(-1) {}
    End Function
End Class

Friend Class TestClass
    Private Sub M()
        For Each item As Item In Item.All()
        Next
        For Each item As Item In Item.All()
        Next
    End Sub
End Class");
    }

    [Fact]
    public async Task TypeNamedLikeVariableBehindANeededQualifierStaysInferredAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"namespace N
{
    class Icon
    {
        public static int Load() { return 1; }
    }
}

class Res
{
    public class Icon
    {
        public static int Load() { return 1; }
    }
}

class TestClass
{
    int M()
    {
        var icon = Res.Icon.Load();
        var other = N.Icon.Load();
        int typed = Res.Icon.Load();
        return icon + other + typed;
    }
}", @"Namespace N
    Friend Class Icon
        Public Shared Function Load() As Integer
            Return 1
        End Function
    End Class
End Namespace

Friend Class Res
    Public Class Icon
        Public Shared Function Load() As Integer
            Return 1
        End Function
    End Class
End Class

Friend Class TestClass
    Private Function M() As Integer
        Dim icon = Res.Icon.Load()
        Dim other = N.Icon.Load()
        Dim typed As Integer = Res.Icon.Load()
        Return icon + other + typed
    End Function
End Class");
    }

    [Fact]
    public async Task LoopVariableNamedLikeHoistedLocalReusesItAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    private int position;

    int Scan(string text)
    {
        int total = 0;
        for (int position = 0; position < text.Length && text[position] == ' '; position++) total++;
        for (int position = 0; position < text.Length; position++) total += position;
        for (int month = 1; month < total; month *= 2) total--;
        for (int month = 1; month <= 12; month++) total += month;
        foreach (var part in text.Split(',')) { if (int.TryParse(part, out int day)) total += day; }
        foreach (var day in new[] { 1, 2 }) total += day;
        foreach (var year in new[] { 1, 2 }) total += year;
        return total + this.position;
    }
}", @"Friend Class TestClass
    Private position As Integer

    Private Function Scan(text As String) As Integer
        Dim total = 0
        Dim position = 0

        While position < text.Length AndAlso text(position) = "" ""c
            total += 1
            position += 1
        End While
        For position = 0 To text.Length - 1
            total += position
        Next
        Dim month = 1

        While month < total
            total -= 1
            month *= 2
        End While
        For month = 1 To 12
            total += month
        Next
        Dim day As Integer = Nothing

        For Each part In text.Split("",""c)
            If Integer.TryParse(part, day) Then total += day
        Next
        For Each day In {1, 2}
            total += day
        Next
        For Each year As Integer In {1, 2}
            total += year
        Next
        Return total + Me.position
    End Function
End Class");
    }

    [Fact]
    public async Task VariableNamedLikeATypeItIsNotStaysInferredAsync()
    {
        // The name can only mean the type of the variable itself, so here "As" wouldn't let the reducer drop the qualifier
        await TestConversionCSharpToVisualBasicAsync(@"using System;
using System.Diagnostics;
using System.IO;

class TestClass
{
    string M(string a, string b)
    {
        var path = Path.Combine(a, b);
        string directory = Directory.GetDirectoryRoot(path);
        var diagnostics = System.Diagnostics.Process.GetProcessById(1);
        var stream = nameof(Stream);
        foreach (var console in Console.Title) directory += console;
        using (var file = File.OpenRead(path)) directory += file.Length;
        return directory + new FileInfo(path).Length + diagnostics.Id + stream;
    }
}", @"Imports System
Imports System.Diagnostics
Imports System.IO

Friend Class TestClass
    Private Function M(a As String, b As String) As String
        Dim path = IO.Path.Combine(a, b)
        Dim directory = IO.Directory.GetDirectoryRoot(path)
        Dim diagnostics = Process.GetProcessById(1)
        Dim stream = NameOf(IO.Stream)
        For Each console In System.Console.Title
            directory += console
        Next
        Using file = IO.File.OpenRead(path)
            directory += file.Length
        End Using
        Return directory & New FileInfo(path).Length.ToString() & diagnostics.Id.ToString() & stream
    End Function
End Class");
    }

    [Fact]
    public async Task GenericTypeNamedLikeVariableKeepsItsQualifierAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class Item<T>
{
    public static Item<T> Create() { return null; }
}

class TestClass
{
    object M()
    {
        var item = Item<int>.Create();
        var other = Item<string>.Create();
        return other;
    }
}", @"Friend Class Item(Of T)
    Public Shared Function Create() As Item(Of T)
        Return Nothing
    End Function
End Class

Friend Class TestClass
    Private Function M() As Object
        Dim item = Global.Item(Of Integer).Create()
        Dim other = Global.Item(Of String).Create()
        Return other
    End Function
End Class");
    }

    [Fact]
    public async Task ForLoopVariableNamedLikeTypeInItsBoundsKeepsTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"enum Month { January, December }
class C
{
    int F()
    {
        int n = 0;
        for (var month = Month.January; month <= Month.December; month++) n++;
        for (Month month = Month.January; month <= Month.December; month++) n++;
        return n;
    }
}", @"Friend Enum Month
    January
    December
End Enum

Friend Class C
    Private Function F() As Integer
        Dim n = 0
        For month As Month = Month.January To Month.December
            n += 1
        Next
        For month As Month = Month.January To Month.December
            n += 1
        Next
        Return n
    End Function
End Class");
    }

    [Fact]
    public async Task ForLoopVariableReusingHoistedLocalNamedLikeTypeInItsBoundsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"enum Month { January, December }
class C
{
    int F()
    {
        int n = 0;
        for (var month = Month.January; month != Month.December; month++) n++;
        for (Month month = Month.January; month <= Month.December; month++) n++;
        return n;
    }
}", @"Friend Enum Month
    January
    December
End Enum

Friend Class C
    Private Function F() As Integer
        Dim n = 0
        Dim month As Month = Month.January

        While month <> Month.December
            n += 1
            month += 1
        End While
        For month = Month.January To Month.December
            n += 1
        Next
        Return n
    End Function
End Class");
    }

    [Fact]
    public async Task ForLoopVariableNamedLikeTypeInItsBoundsBesideLocalOfOtherBranchKeepsTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"enum Month { January, December }
class C
{
    int F(bool c)
    {
        int n = 0;
        if (c) { var month = Month.January; n += (int)month; }
        else { for (Month month = Month.January; month <= Month.December; month++) n++; }
        return n;
    }
}", @"Friend Enum Month
    January
    December
End Enum

Friend Class C
    Private Function F(c As Boolean) As Integer
        Dim n = 0
        If c Then
            Dim month As Month = Month.January
            n += month
        Else
            For month As Month = Month.January To Month.December
                n += 1
            Next
        End If
        Return n
    End Function
End Class");
    }

    [Fact]
    public async Task LoopVariableNamedLikeNamespaceKeepsTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"namespace Entity
{
    class E { }
}

class TestClass
{
    void M(string[] list)
    {
        foreach (var entity in list) { }
        foreach (string entity in list) { }
    }
}", @"Namespace Entity
    Friend Class E
    End Class
End Namespace

Friend Class TestClass
    Private Sub M(list As String())
        For Each entity As String In list
        Next
        For Each entity As String In list
        Next
    End Sub
End Class");
    }

    [Fact]
    public async Task LoopVariableNamedLikeSetterValueIsRenamedAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class C
{
    int total;
    int[] values = new int[0];
    public int P
    {
        set
        {
            // VALUE must get another name than Value
            int VALUE = 1;
            foreach (var Value in values) total += Value;
            total += value + VALUE;
        }
    }
}", @"Friend Class C
    Private total As Integer
    Private values As Integer() = New Integer(-1) {}
    Public WriteOnly Property P As Integer
        Set(value As Integer)
            ' VALUE must get another name than Value
            Dim lVALUE1 = 1
            For Each lValue In values
                total += lValue
            Next
            total += value + lVALUE1
        End Set
    End Property
End Class");
    }

    [Fact]
    public async Task LoopVariableNamedLikeIndexerParameterInSetterIsRenamedAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class C
{
    int total;
    int[] values = new int[0];
    public int this[int Index]
    {
        set
        {
            foreach (var index in values) total += index + Index + value;
        }
    }
}", @"Friend Class C
    Private total As Integer
    Private values As Integer() = New Integer(-1) {}
    Default Public WriteOnly Property Item(Index As Integer) As Integer
        Set(value As Integer)
            For Each lIndex In values
                total += lIndex + Index + value
            Next
        End Set
    End Property
End Class");
    }

    [Fact]
    public async Task LambdaParameterNamedLikeSetterValueIsRenamedAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;

class C
{
    int total;
    public int P
    {
        set
        {
            Action<int> add = Value => { total += Value; };
            add(value);
        }
    }
}", @"Imports System

Friend Class C
    Private total As Integer
    Public WriteOnly Property P As Integer
        Set(value As Integer)
            Dim add As Action(Of Integer) = Sub(pValue) total += pValue
            add(value)
        End Set
    End Property
End Class");
    }

    [Fact]
    public async Task LoopVariableNamedLikeAddHandlerValueIsRenamedAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;

class C
{
    EventHandler handlers;
    EventHandler[] all = new EventHandler[0];
    public event EventHandler E
    {
        add
        {
            foreach (var Value in all) handlers += Value;
            handlers += value;
        }
        remove { handlers -= value; }
    }
}", @"Imports System

Friend Class C
    Private handlers As EventHandler
    Private all As EventHandler() = New EventHandler(-1) {}
    Public Custom Event E As EventHandler
        AddHandler(value As EventHandler)
            For Each lValue In all
                handlers = [Delegate].Combine(handlers, lValue)
            Next
            handlers = [Delegate].Combine(handlers, value)
        End AddHandler
        RemoveHandler(value As EventHandler)
            handlers = [Delegate].Remove(handlers, value)
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
            handlers?(sender, e)
        End RaiseEvent
    End Event
End Class");
    }

    [Fact]
    public async Task VariablesWithoutAnotherMeaningStayInferredAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System.Linq;

class Item
{
    public static Item[] All() { return new Item[0]; }
}

class TestClass
{
    string Name { get; set; }

    void M(int[] numbers, Item[] items)
    {
        foreach (Item item in items) { }
        foreach (var item in items) { }
        var res = from n in numbers where n > 5 select n;
        foreach (var n in res) { }
        foreach (int n in res) { }
        for (int i = 0; i < 3; i++) { }
        for (var i = 0; i < 3; i++) { }
        var name = Name;
        var other = new Item();
    }
}", @"Imports System.Linq

Friend Class Item
    Public Shared Function All() As Item()
        Return New Item(-1) {}
    End Function
End Class

Friend Class TestClass
    Private Property Name As String

    Private Sub M(numbers As Integer(), items As Item())
        For Each item In items
        Next
        For Each item In items
        Next
        Dim res = From n In numbers Where n > 5 Select n
        For Each n In res
        Next
        For Each n In res
        Next
        For i = 0 To 2
        Next
        For i = 0 To 2
        Next
        Dim name = Me.Name
        Dim other = New Item()
    End Sub
End Class");
    }

    [Fact]
    public async Task ForEachStatementWithVarAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod(int[] values)
    {
        foreach (var val in values)
        {
            if (val == 2)
                continue;
            if (val == 3)
                break;
        }
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(values As Integer())
        For Each val As Integer In values
            If val = 2 Then Continue For
            If val = 3 Then Exit For
        Next
    End Sub
End Class");
    }

    [Fact]
    public async Task SyncLockStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod(object nullObject)
    {
        if (nullObject == null)
            throw new ArgumentNullException(nameof(nullObject));
        lock (nullObject) {
            Console.WriteLine(nullObject);
        }
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(nullObject As Object)
        If nullObject Is Nothing Then Throw New ArgumentNullException(NameOf(nullObject))
        SyncLock nullObject
            Console.WriteLine(nullObject)
        End SyncLock
    End Sub
End Class

2 source compilation errors:
CS0246: The type or namespace name 'ArgumentNullException' could not be found (are you missing a using directive or an assembly reference?)
CS0103: The name 'Console' does not exist in the current context");
    }

    [Fact]
    public async Task ForWithUnknownConditionAndSingleStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod(int i, int[] b, int[] s, int end, bool unknownCondition)
    {
        for (i = 0; unknownCondition; i++)
            b[i] = s[i];
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(i As Integer, b As Integer(), s As Integer(), [end] As Integer, unknownCondition As Boolean)
        i = 0

        While unknownCondition
            b(i) = s(i)
            i += 1
        End While
    End Sub
End Class");
    }

    [Fact]
    public async Task ForWithUnknownConditionAndBlockAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClassForWithUnknownConditionAndBlockAsync
{
    void TestMethod(int i, int[] b, int[] s, int end, bool unknownCondition)
    {
        for (i = 0; unknownCondition; i++) { // Increment moves to bottom of loop
            b[i] = s[i];
        }
    }
}", @"Friend Class TestClassForWithUnknownConditionAndBlockAsync
    Private Sub TestMethod(i As Integer, b As Integer(), s As Integer(), [end] As Integer, unknownCondition As Boolean)
        i = 0

        While unknownCondition
            b(i) = s(i)
            i += 1 ' Increment moves to bottom of loop
        End While
    End Sub
End Class");
    }

    [Fact]
    public async Task ForWithSingleStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClassForWithSingleStatementAsync
{
    void TestMethod(int i, int[] b, int[] s, int end)
    {
        for (i = 0; i < end; i++) b[i] = s[i];
    }
}", @"Friend Class TestClassForWithSingleStatementAsync
    Private Sub TestMethod(i As Integer, b As Integer(), s As Integer(), [end] As Integer)
        For i = 0 To [end] - 1
            b(i) = s(i)
        Next
    End Sub
End Class");
    }

    [Fact]
    public async Task ForWithNegativeStepAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod(int[] b, int[] s, int nbMessage)
    {
        for (int m=nbMessage;m>0;m--)
        {
            // Loop body
        }
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(b As Integer(), s As Integer(), nbMessage As Integer)
        For m = nbMessage To 1 Step -1
            ' Loop body
        Next
    End Sub
End Class");
    }

    [Fact]
    public async Task ForWithBlockAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        for (i = 0; i < end; i++) {
            b[i] = s[i];
        }
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        For i = 0 To [end] - 1
            b(i) = s(i)
        Next
    End Sub
End Class

4 source compilation errors:
CS0103: The name 'i' does not exist in the current context
CS0103: The name 'end' does not exist in the current context
CS0103: The name 'b' does not exist in the current context
CS0103: The name 's' does not exist in the current context
3 target compilation errors:
BC30451: 'end' is not declared. It may be inaccessible due to its protection level.
BC30451: 'b' is not declared. It may be inaccessible due to its protection level.
BC30451: 's' is not declared. It may be inaccessible due to its protection level.");
    }

    [Fact]
    public async Task ForWithBlockDecrementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        for (i = end; i > 0; i--) {
            b[i] = s[i];
        }
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        For i = [end] To 1 Step -1
            b(i) = s(i)
        Next
    End Sub
End Class

4 source compilation errors:
CS0103: The name 'i' does not exist in the current context
CS0103: The name 'end' does not exist in the current context
CS0103: The name 'b' does not exist in the current context
CS0103: The name 's' does not exist in the current context
3 target compilation errors:
BC30451: 'end' is not declared. It may be inaccessible due to its protection level.
BC30451: 'b' is not declared. It may be inaccessible due to its protection level.
BC30451: 's' is not declared. It may be inaccessible due to its protection level.");
    }
    [Fact]
    public async Task ForWithDateTimeVariablesAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    void TestMethod() {
        int summary = 0;
        for (int month = 1; month <= 12; month++) {
            summary += month;
        }
    }
}",
            @"Friend Class TestClass
    Private Sub TestMethod()
        Dim summary = 0
        For month As Integer = 1 To 12
            summary += month
        Next
    End Sub
End Class");
    }
    [Fact(Skip = "Should we rename, or add If True End If block?")]
    public async Task Conflict_DeclarationsAfterConvertionForToWhileAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    double height;
    void TestMethod() {
        for(double y = 0d; y < height; y += 10d)
            Draw(y);
        for(double y = 0d; y < height; y += 20d)
            Draw(y);
    }
    void Draw(double height) {
    }
}",
            @"Friend Class TestClass
    Private height As Double

    Private Sub TestMethod()
        Dim y = 0R

        While y < height
            Draw(y)
            y += 10R
        End While

        Dim y = 0R

        While y < height
            Draw(y)
            y += 20R
        End While
    End Sub

    Private Sub Draw(ByVal height As Double)
    End Sub
End Class");
    }
    [Fact]
    public async Task SubWithForEach_MultilineAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    void TestMethod(IEnumerable<int> counts) {
        int summary = 0;
        Action action = () => {
            foreach(var c in counts) {
                var current = c;
                summary += current;
            }
        };
    }
}",
            @"Friend Class TestClass
    Private Sub TestMethod(counts As IEnumerable(Of Integer))
        Dim summary = 0
        Dim action As Action = Sub()
                                   For Each c In counts
                                       Dim current = c
                                       summary += current
                                   Next
                               End Sub
    End Sub
End Class

2 source compilation errors:
CS0246: The type or namespace name 'IEnumerable<>' could not be found (are you missing a using directive or an assembly reference?)
CS0246: The type or namespace name 'Action' could not be found (are you missing a using directive or an assembly reference?)");
    }

    [Fact]
    public async Task ForTupleDeconstructionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public class SolutionConverter
{
    private static string ApplyReplacements(string originalText, IEnumerable<(string, string)> replacements)
    {
        foreach (var (oldValue, newValue) in replacements)
        {
            originalText = Regex.Replace(originalText, oldValue, newValue, RegexOptions.IgnoreCase);
        }

        return originalText;
    }
}", @"Public Class SolutionConverter
    Private Shared Function ApplyReplacements(originalText As String, replacements As IEnumerable(Of (String, String))) As String
        For Each oldValueNewValue In replacements
            Dim oldValue = oldValueNewValue.Item1
            Dim newValue = oldValueNewValue.Item2
            originalText = Regex.Replace(originalText, oldValue, newValue, RegexOptions.IgnoreCase)
        Next

        Return originalText
    End Function
End Class

5 source compilation errors:
CS0246: The type or namespace name 'IEnumerable<>' could not be found (are you missing a using directive or an assembly reference?)
CS8130: Cannot infer the type of implicitly-typed deconstruction variable 'oldValue'.
CS8130: Cannot infer the type of implicitly-typed deconstruction variable 'newValue'.
CS0103: The name 'Regex' does not exist in the current context
CS0103: The name 'RegexOptions' does not exist in the current context
2 target compilation errors:
BC30451: 'Regex' is not declared. It may be inaccessible due to its protection level.
BC30451: 'RegexOptions' is not declared. It may be inaccessible due to its protection level.");
    }

    [Fact]
    public async Task LabeledAndForStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class GotoTest1
{
    static void Main()
    {
        int x = 200, y = 4;
        int count = 0;
        string[,] array = new string[x, y];

        for (int i = 0; i < x; i++)

            for (int j = 0; j < y; j++)
                array[i, j] = (++count).ToString();

        Console.Write(""Enter the number to search for: "");

        string myNumber = Console.ReadLine();

                for (int i = 0; i < x; i++)
                {
                    for (int j = 0; j < y; j++)
                    {
                        if (array[i, j].Equals(myNumber))
                        {
                            goto Found;
                        }
                    }
                }

            Console.WriteLine(""The number {0} was not found."", myNumber);
            goto Finish;

        Found:
            Console.WriteLine(""The number {0} is found."", myNumber);

        Finish:
            Console.WriteLine(""End of search."");

            Console.WriteLine(""Press any key to exit."");
            Console.ReadKey();
        }
    }", @"Friend Class GotoTest1
    Friend Shared Sub Main()
        Dim x = 200, y = 4
        Dim count = 0
        Dim array = New String(x - 1, y - 1) {}

        For i = 0 To x - 1

            For j = 0 To y - 1
                array(i, j) = Threading.Interlocked.Increment(count).ToString()
            Next
        Next

        Console.Write(""Enter the number to search for: "")

        Dim myNumber As String = Console.ReadLine()

        For i = 0 To x - 1
            For j = 0 To y - 1
                If array(i, j).Equals(myNumber) Then
                    GoTo Found
                End If
            Next
        Next

        Console.WriteLine(""The number {0} was not found."", myNumber)
        GoTo Finish

Found:
        Console.WriteLine(""The number {0} is found."", myNumber)

Finish:
        Console.WriteLine(""End of search."")

        Console.WriteLine(""Press any key to exit."")
        Console.ReadKey()
    End Sub
End Class

1 source compilation errors:
CS0103: The name 'Console' does not exist in the current context");
    }

    [Fact]
    public async Task ThrowStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod(object nullObject)
    {
        if (nullObject == null)
            throw new ArgumentNullException(nameof(nullObject));
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(nullObject As Object)
        If nullObject Is Nothing Then Throw New ArgumentNullException(NameOf(nullObject))
    End Sub
End Class

1 source compilation errors:
CS0246: The type or namespace name 'ArgumentNullException' could not be found (are you missing a using directive or an assembly reference?)");
    }

    [Fact]
    public async Task AddRemoveHandlerAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;

class TestClass
{
    public event EventHandler SomethingHappening;

    void TestMethod(EventHandler e)
    {
        this.SomethingHappening += e;
        SomethingHappening += MyHandler;
    }

    void TestMethod2(EventHandler e)
    {
        this.SomethingHappening -= e;
        SomethingHappening -= MyHandler;
    }

    void MyHandler(object sender, EventArgs e)
    {

    }
}", @"Imports System

Friend Class TestClass
    Public Event SomethingHappening As EventHandler

    Private Sub TestMethod(e As EventHandler)
        AddHandler SomethingHappening, e
        AddHandler SomethingHappening, AddressOf MyHandler
    End Sub

    Private Sub TestMethod2(e As EventHandler)
        RemoveHandler SomethingHappening, e
        RemoveHandler SomethingHappening, AddressOf MyHandler
    End Sub

    Private Sub MyHandler(sender As Object, e As EventArgs)

    End Sub
End Class");
    }
    [Fact]
    public async Task AddHandlerInSimpleLambdaAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
using System.ComponentModel;
using System.Collections.Generic;

class TestClass {
    List<INotifyPropertyChanged> items;

    void TestMethod(EventHandler e) {
        items.ForEach(x => x.PropertyChanged += OnItemPropertyChanged);
    }

    void OnItemPropertyChanged(object sender, PropertyChangedEventArgs e) { }
}",
            @"Imports System
Imports System.ComponentModel
Imports System.Collections.Generic

Friend Class TestClass
    Private items As List(Of INotifyPropertyChanged)

    Private Sub TestMethod(e As EventHandler)
        items.ForEach(Sub(x) AddHandler x.PropertyChanged, AddressOf OnItemPropertyChanged)
    End Sub

    Private Sub OnItemPropertyChanged(sender As Object, e As PropertyChangedEventArgs)
    End Sub
End Class");
    }
        

    [Fact]
    public async Task ObjectCreationExpressionNotAsStatementAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
using System.IO;

class Item {
    public void Use() { }
}

class TestClass {
    void TestMethod(bool condition) {
        new Item().Use();
        var item = new Item();
        using (new MemoryStream()) { }
        Func<Item> create = () => new Item();
        if (condition) item.Use();
    }
    Item Create() => new Item();
}",
            @"Imports System
Imports System.IO

Friend Class Item
    Public Sub Use()
    End Sub
End Class

Friend Class TestClass
    Private Sub TestMethod(condition As Boolean)
        Call New Item().Use()
        Dim item = New Item()
        Using New MemoryStream()
        End Using
        Dim create As Func(Of Item) = Function() New Item()
        If condition Then item.Use()
    End Sub
    Private Function Create() As Item
        Return New Item()
    End Function
End Class");
    }

    [Fact]
    public async Task ObjectCreationExpressionAsStatementAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
using System.Collections.Generic;

class Registered {
    public int Value { get; set; }
    public Registered(List<Registered> owner) {
        owner.Add(this);
    }
}

struct Point {
    public Point(int x) { }
}

class TestClass {
    void TestMethod(List<Registered> owner, bool condition) {
        new Registered(owner);
        new Registered(owner) { Value = 1 };
        new List<int> { 1 };
        new Point(1);
        if (condition) new Registered(owner);
        for (new Registered(owner); condition; new Registered(owner)) { }
        Action register = () => new Registered(owner);
        Action registerInBlock = () => { new Registered(owner); };
    }
    void Register(List<Registered> owner) => new Registered(owner);
    TestClass(List<Registered> owner) => new Registered(owner);
}",
            @"Imports System
Imports System.Collections.Generic

Friend Class Registered
    Public Property Value As Integer
    Public Sub New(owner As List(Of Registered))
        owner.Add(Me)
    End Sub
End Class

Friend Structure Point
    Public Sub New(x As Integer)
    End Sub
End Structure

Friend Class TestClass
    Private Sub TestMethod(owner As List(Of Registered), condition As Boolean)
        With New Registered(owner)
        End With
        With New Registered(owner) With {
            .Value = 1
        }
        End With
        With New List(Of Integer) From {
            1
        }
        End With
        With New Point(1)
        End With
        If condition Then
            With New Registered(owner)
            End With
        End If
        With New Registered(owner)
        End With

        While condition

            With New Registered(owner)
            End With
        End While
        Dim register As Action = Sub()
                                     With New Registered(owner)
                                     End With
                                 End Sub
        Dim registerInBlock As Action = Sub()
                                            With New Registered(owner)
                                            End With
                                        End Sub
    End Sub
    Private Sub Register(owner As List(Of Registered))
        With New Registered(owner)
        End With
    End Sub
    Private Sub New(owner As List(Of Registered))
        With New Registered(owner)
        End With
    End Sub
End Class");
    }

    [Fact]
    public async Task SelectCase1Async()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod(int number)
    {
        switch (number) {
            case 0:
            case 1:
            case 2:
                Console.Write(""number is 0, 1, 2"");
                break;
            case 3:
                Console.Write(""section 3"");
                goto case 5;
            case 4:
                Console.Write(""section 4"");
                goto default;
            default:
                Console.Write(""default section""); // Block moves to end - 1
                break; // Block moves to end - 2
            case 5:
                Console.Write(""section 5"");
                break;
        }
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(number As Integer)
        Select Case number
            Case 0, 1, 2
                Console.Write(""number is 0, 1, 2"")
            Case 3
                Console.Write(""section 3"")
                GoTo _Select0_Case5
            Case 4
                Console.Write(""section 4"")
                GoTo _Select0_CaseDefault
            Case 5
_Select0_Case5:
                Console.Write(""section 5"")
            Case Else
_Select0_CaseDefault:
                Console.Write(""default section"") ' Block moves to end - 1
                ' Block moves to end - 2
        End Select
    End Sub
End Class

1 source compilation errors:
CS0103: The name 'Console' does not exist in the current context");
    }

    [Fact]
    public async Task SelectCase_WithDotInCaseLabelAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod(double number)
    {
        switch (number) {
            case 3:
                Console.Write(""section 3"");
                goto case 5.5;
            case 5.5:
                Console.Write(""section 5"");
                break;
        }
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(number As Double)
        Select Case number
            Case 3
                Console.Write(""section 3"")
                GoTo _Select0_Case5_5
            Case 5.5
_Select0_Case5_5:
                Console.Write(""section 5"")
        End Select
    End Sub
End Class

1 source compilation errors:
CS0103: The name 'Console' does not exist in the current context");
    }

    [Fact]
    public async Task SelectCase_WithVarWhenClauseAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    public bool IsFive(int aNum)
    {
        switch (aNum)
        {
            case var case2 when case2 == 5:
            {
                return true;
            }
        }
        return false;
    }
}", @"Friend Class TestClass
    Public Function IsFive(aNum As Integer) As Boolean
        Select Case aNum
            Case = 5
                Return True
        End Select
        Return False
    End Function
End Class");
    }

    [Fact]
    public async Task SelectCase_WithRelationalPatternAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    public void Classify(int n)
    {
        switch (n) {
            case < 0:
                System.Console.Write(""negative"");
                break;
            case >= 0:
                System.Console.Write(""non-negative"");
                break;
        }
    }
}", @"Friend Class TestClass
    Public Sub Classify(n As Integer)
        Select Case n
            Case < 0
                Console.Write(""negative"")
            Case >= 0
                Console.Write(""non-negative"")
        End Select
    End Sub
End Class");
    }

    [Fact]
    public async Task TryCatchAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    static bool Log(string message)
    {
        Console.WriteLine(message);
        return false;
    }

    void TestMethod(int number)
    {
        try {
            Console.WriteLine(""try"");
        } catch (Exception e) {
            Console.WriteLine(""catch1"");
        } catch {
            Console.WriteLine(""catch all"");
        } finally {
            Console.WriteLine(""finally"");
        }
        try {
            Console.WriteLine(""try"");
        } catch (System.IO.IOException) {
            Console.WriteLine(""catch1"");
        } catch (Exception e) when (Log(e.Message)) {
            Console.WriteLine(""catch2"");
        }
        try {
            Console.WriteLine(""try"");
        } finally {
            Console.WriteLine(""finally"");
        }
    }
}", @"Friend Class TestClass
    Private Shared Function Log(message As String) As Boolean
        Console.WriteLine(message)
        Return False
    End Function

    Private Sub TestMethod(number As Integer)
        Try
            Console.WriteLine(""try"")
        Catch e As Exception
            Console.WriteLine(""catch1"")
        Catch
            Console.WriteLine(""catch all"")
        Finally
            Console.WriteLine(""finally"")
        End Try
        Try
            Console.WriteLine(""try"")
        Catch __unusedIOException1__ As IOException
            Console.WriteLine(""catch1"")
        Catch e As Exception When Log(e.Message)
            Console.WriteLine(""catch2"")
        End Try
        Try
            Console.WriteLine(""try"")
        Finally
            Console.WriteLine(""finally"")
        End Try
    End Sub
End Class

2 source compilation errors:
CS0103: The name 'Console' does not exist in the current context
CS0246: The type or namespace name 'Exception' could not be found (are you missing a using directive or an assembly reference?)");
    }

    [Fact]
    public async Task YieldAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System.Collections.Generic;

class TestClass
{
    IEnumerable<int> TestMethod(int number)
    {
        if (number < 0)
            yield break;
        for (int i = 0; i < number; i++)
            yield return i;
    }
}", @"Imports System.Collections.Generic

Friend Class TestClass
    Private Iterator Function TestMethod(number As Integer) As IEnumerable(Of Integer)
        If number < 0 Then Return
        For i = 0 To number - 1
            Yield i
        Next
    End Function
End Class");
    }

    [Fact]
    public async Task Call_ObjectCreationExpressionInInvocationExpressionAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    int field;
    TestClass(int param) {
        this.field = param;
    }
    
    static void TestMethod() {
        new TestClass(10).Initialize();
    }
    void Initialize() { }
}",
            @"Friend Class TestClass
    Private field As Integer
    Private Sub New(param As Integer)
        field = param
    End Sub

    Private Shared Sub TestMethod()
        Call New TestClass(10).Initialize()
    End Sub
    Private Sub Initialize()
    End Sub
End Class");
    }
    [Fact]
    public async Task Call_ObjectCreationExpression_FluidCallsAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Threading.Tasks;

public class TestClass {
    static void TestMethod() {
        (new TaskFactory() as TaskFactory)
            .StartNew(new System.Action(() => { }))
            .ContinueWith(t => {}, TaskContinuationOptions.ExecuteSynchronously)
            .ContinueWith(t => {});
    }
}",
            @"Imports System.Threading.Tasks

Public Class TestClass
    Private Shared Sub TestMethod()
        Call TryCast(New TaskFactory(), TaskFactory).StartNew(New Action(Sub()
                                                                         End Sub)).ContinueWith(Sub(t)
                                                                                                End Sub, TaskContinuationOptions.ExecuteSynchronously).ContinueWith(Sub(t)
                                                                                                                                                                    End Sub)
    End Sub
End Class");
    }

    [Fact]
    public async Task Call_Lambda_CSharpDoesntHaveThisFunctionalityAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public class TestClass {
    public void TestMethod() {
        (() => Console.WriteLine(""Hello""))(); //compilation error in C#
    }
}",
            @"Imports System

Public Class TestClass
    Public Sub TestMethod()
        Call (Sub() Console.WriteLine(""Hello""))() 'compilation error in C#
    End Sub
End Class

1 source compilation errors:
CS0149: Method name expected");
    }

    [Fact]
    public async Task SwitchExpressionInReturnStatementIssue983Async()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public enum SymbolKind { Field, Local, Method, NamedType, Property }

public interface ISymbol
{
    SymbolKind Kind { get; }
    string Name { get; }
}

public class TestClass
{
    private static string GetName(ISymbol declaration) => declaration.Name;

    private static string GetBaseForNewName(ISymbol declaration)
    {
        string name = GetName(declaration);
        return declaration.Kind switch {
            SymbolKind.Method => name + ""Method"",
            SymbolKind.Property => name + ""Prop"",
            SymbolKind.NamedType => name + ""Type"",
            SymbolKind.Field => name + ""Field"",
            _ => declaration.Kind.ToString().ToLowerInvariant()[0] + name.Substring(0, 1).ToUpperInvariant() + name.Substring(1)
        };
    }
}", @"Public Enum SymbolKind
    Field
    Local
    Method
    NamedType
    [Property]
End Enum

Public Interface ISymbol
    ReadOnly Property Kind As SymbolKind
    ReadOnly Property Name As String
End Interface

Public Class TestClass
    Private Shared Function GetName(declaration As ISymbol) As String
        Return declaration.Name
    End Function

    Private Shared Function GetBaseForNewName(declaration As ISymbol) As String
        Dim name = GetName(declaration)
        Select Case declaration.Kind
            Case SymbolKind.Method
                Return name & ""Method""
            Case SymbolKind.Property
                Return name & ""Prop""
            Case SymbolKind.NamedType
                Return name & ""Type""
            Case SymbolKind.Field
                Return name & ""Field""
            Case Else
                Return declaration.Kind.ToString().ToLowerInvariant()(0).ToString() & name.Substring(0, 1).ToUpperInvariant() & name.Substring(1)
        End Select
    End Function
End Class");
    }

    [Fact]
    public async Task SwitchExpressionInStatementPositionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;
using System.Linq;

public enum Size { Small, Medium, Large }

public interface IShape { }
public class Circle : IShape { }
public class Square : IShape { }

public class TestClass
{
    private string _label;

    public IShape Create(string name)
    {
        return name switch {
            ""circle"" => new Circle(),
            ""square"" => new Square() as IShape,
            _ => null
        };
    }

    public string Describe(int count) => count switch {
        < 0 => throw new ArgumentOutOfRangeException(nameof(count)),
        0 => ""none"",
        1 or 2 => ""few"",
        >= 3 and <= 9 => ""some"",
        _ => count.ToString()
    };

    public object Boxed(bool exact) {
        return exact switch { true => 1, _ => 2.5 };
    }

    public int Length => _label switch { ""S"" => 1, _ => 2 };

    public int Weight(Size size)
    {
        var weight = size switch {
            Size.Small => 1,
            Size.Medium => 2,
            Size.Large => 3
        };
        _label = size switch { Size.Small => ""S"", _ => ""L"" };
        string[] names = new[] { 1, 2 }.Select(n => n switch { 1 => ""one"", _ => ""other"" }).ToArray();
        return weight;
    }
}", @"Imports System
Imports System.Linq

Public Enum Size
    Small
    Medium
    Large
End Enum

Public Interface IShape
End Interface

Public Class Circle
    Implements IShape
End Class

Public Class Square
    Implements IShape
End Class

Public Class TestClass
    Private _label As String

    Public Function Create(name As String) As IShape
        Select Case name
            Case ""circle""
                Return New Circle()
            Case ""square""
                Return TryCast(New Square(), IShape)
            Case Else
                Return Nothing
        End Select
    End Function

    Public Function Describe(count As Integer) As String
        Select Case count
            Case < 0
                Throw New ArgumentOutOfRangeException(NameOf(count))
            Case 0
                Return ""none""
            Case 1, 2
                Return ""few""
            Case 3 To 9
                Return ""some""
            Case Else
                Return count.ToString()
        End Select
    End Function

    Public Function Boxed(exact As Boolean) As Object
        Select Case exact
            Case True
                Return CType(1, Double)
            Case Else
                Return 2.5
        End Select
    End Function

    Public ReadOnly Property Length As Integer
        Get

            Select Case _label
                Case ""S""
                    Return 1
                Case Else
                    Return 2
            End Select
        End Get
    End Property

    Public Function Weight(size As Size) As Integer
        Dim lWeight As Integer

        Select Case size
            Case Size.Small
                lWeight = 1
            Case Size.Medium
                lWeight = 2
            Case Size.Large
                lWeight = 3
            Case Else
                Throw New InvalidOperationException()
        End Select
        Select Case size
            Case Size.Small
                _label = ""S""
            Case Else
                _label = ""L""
        End Select
        Dim names As String() = {1, 2}.[Select](Function(n)
                                                    Select Case n
                                                        Case 1
                                                            Return ""one""
                                                        Case Else
                                                            Return ""other""
                                                    End Select
                                                End Function).ToArray()
        Return lWeight
    End Function
End Class");
    }

    [Fact]
    public async Task SwitchExpressionNotInStatementPositionOrWithPatternsVbCantCaseIsNotConvertedAsync()
    {
        var convertedCode = await ConvertAsync<CSToVBConversion>(@"public class TestClass
{
    public string NullArm(string s) { return s switch { null => ""none"", _ => s }; }
    public string EmptyArm(string s) { return s switch { """" => ""empty"", _ => s }; }
    public string TypeArm(object o) { return o switch { string text => text, _ => """" }; }
    public string Guarded(int i) { return i switch { var x when x > 1 => ""big"", _ => ""small"" }; }
    public void Argument(int i) { System.Console.WriteLine(i switch { 1 => ""one"", _ => ""other"" }); }
    public int OpenType<T>(T t) where T : struct { return t switch { 1 => 1, _ => 0 }; }
    public void Discard(int i) { _ = i switch { 1 => i, _ => throw new System.ArgumentException() }; }
    public void Anonymous(int i) { var a = i switch { 1 => new { A = 1 }, _ => new { A = 2 } }; }
    public string GuardedBody(int i) => i switch { var x when x > 1 => ""big"", _ => ""small"" };
    public System.Func<int, string> GuardedLambda() { return i => i switch { var x when x > 1 => ""big"", _ => ""small"" }; }
}");

        Assert.DoesNotContain("Select Case", convertedCode);
        Assert.Contains("Public Function GuardedBody(i As Integer) As String", convertedCode);
        Assert.Contains("Return Function(i)", convertedCode);
    }
}
