using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ICSharpCode.CodeConverter.Tests.TestRunners;
using ICSharpCode.CodeConverter.VB;
using Xunit;

namespace ICSharpCode.CodeConverter.Tests.VB;

public class ExpressionTests : ConverterTestBase
{
    [Fact]
    public async Task ReturnUncheckedAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"internal static class Hash
{
    internal static int Combine(int newKey, int currentKey)
    {
        return unchecked((currentKey * (int)0xA5555529) + newKey);
    }
}", @"Friend Module Hash
    Friend Function Combine(newKey As Integer, currentKey As Integer) As Integer
        Return currentKey * CInt(&HA5555529UI) + newKey
    End Function
End Module

1 target compilation errors:
BC30439: Constant expression not representable in type 'Integer'.");
    }

    [Fact]
    public async Task MultilineStringAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod()
    {
        var x = @""Hello,
World!"";
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim x = ""Hello,
World!""
    End Sub
End Class");
    }

    [Fact]
    public async Task StringInterpolationWithDoubleQuotesAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System; //Not required in VB due to global imports

namespace global::InnerNamespace
{
    public class Test
    {
        public string StringInter(string t, DateTime dt)
        {
            var a = $""pre{t} t"";
            var b = $""pre{t} \"" t"";
            var c = $@""pre{t} """"\ t"";
            var d = $""pre{t + ""\""""} \"" t"";
            var e = $@""pre{t + ""\""""} """"\ t"";
            var f = $""pre{{escapedBraces}}{dt,4:hh}"";
            return a + b + c + d + e + f;
        }
    }
}",
            @"
Namespace Global.InnerNamespace
    Public Class Test
        Public Function StringInter(t As String, dt As Date) As String
            Dim a = $""pre{t} t""
            Dim b = $""pre{t} """" t""
            Dim c = $""pre{t} """"\ t""
            Dim d = $""pre{t & """"""""} """" t""
            Dim e = $""pre{t & """"""""} """"\ t""
            Dim f = $""pre{{escapedBraces}}{dt,4:hh}""
            Return a & b & c & d & e & f
        End Function
    End Class
End Namespace

1 source compilation errors:
CS7000: Unexpected use of an aliased name");
    }
    [Fact]
    public async Task StringInterpolationWithDateFormatAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public class Test
{
    public string InterStringDateFormat(DateTime dt)
    {
        string a = $""Soak: {dt: d\\.h\\:mm\\:ss\\.f}"";
        return a;
    }
}",  @"
Public Class Test
    Public Function InterStringDateFormat(dt As Date) As String
        Dim a = $""Soak: {dt: d\.h\:mm\:ss\.f}""
        Return a
    End Function
End Class"
            ,hasLineCommentConversionIssue:true);
    }

    [Fact]
    public async Task ConditionalExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod(string str)
    {
        bool result = (str == """") ? true : false;
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(str As String)
        Dim result = If(Equals(str, """"), True, False)
    End Sub
End Class");
    }

    [Fact]
    public async Task DefaultLiteralExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public class DefaultLiteralExpression {

    public bool Foo {
        get {
	        return (Bar == default);
        }
    }

    public int Bar;

}", @"Public Class DefaultLiteralExpression

    Public ReadOnly Property Foo As Boolean
        Get
            Return Bar = Nothing
        End Get
    End Property

    Public Bar As Integer

End Class");
    }

    [Fact]
    public async Task IsNullExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public class Test {

    public bool Foo {
        get {
	    return (Bar is null); //Crashes conversion to VB
        }
    }

    public string Bar;

}", @"Public Class Test

    Public ReadOnly Property Foo As Boolean
        Get
            Return Bar Is Nothing 'Crashes conversion to VB
        End Get
    End Property

    Public Bar As String

End Class");
    }

    [Fact]
    public async Task BadAssignInCaseOfSubAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class TestClass {
    public void TestMethod(int b) {
        int a;
        DoAction(() => a = b);
        int c = DoFunc(() => a = b);
    }
    public void DoAction(System.Action action) {
        action();
    }
    public int DoFunc(System.Func<int> func) {
        return func();
    }
}", @"Public Class TestClass
    Public Sub TestMethod(b As Integer)
        Dim a As Integer
        DoAction(Sub() a = b)
        Dim c = Me.DoFunc(Function() CSharpImpl.__Assign(a, b))
    End Sub
    Public Sub DoAction(action As Action)
        action()
    End Sub
    Public Function DoFunc(func As Func(Of Integer)) As Integer
        Return func()
    End Function

    Private Class CSharpImpl
        <Obsolete(""Please refactor calling code to use normal Visual Basic assignment"")>
        Shared Function __Assign(Of T)(ByRef target As T, value As T) As T
            target = value
            Return value
        End Function
    End Class
End Class");
    }

    [Fact]
    public async Task IfIsPatternExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    private static int GetLength(object node)
    {
        if (node is string s)
        {
            return s.Length;
        }

        return -1;
    }
}", @"Friend Class TestClass
    Private Shared Function GetLength(node As Object) As Integer
        Dim s As String = Nothing

        If CSharpImpl.__Assign(s, TryCast(node, String)) IsNot Nothing Then
            Return s.Length
        End If

        Return -1
    End Function

    Private Class CSharpImpl
        <Obsolete(""Please refactor calling code to use normal Visual Basic assignment"")>
        Shared Function __Assign(Of T)(ByRef target As T, value As T) As T
            target = value
            Return value
        End Function
    End Class
End Class");
    }

    [Fact]
    public async Task NegatedTypePatternExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    private static bool IsNotString(object node)
    {
        return node is not string;
    }
}", @"Friend Class TestClass
    Private Shared Function IsNotString(node As Object) As Boolean
        Return TypeOf node IsNot String
    End Function
End Class");
    }

    [Fact]
    public async Task NegatedNullPatternExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    private static bool IsNotNull(object node)
    {
        return node is not null;
    }
}", @"Friend Class TestClass
    Private Shared Function IsNotNull(node As Object) As Boolean
        Return node IsNot Nothing
    End Function
End Class");
    }

    [Fact]
    public async Task NegatedNamedTypePatternExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class Picture
{
}

class TestClass
{
    private static bool IsNotPicture(object node)
    {
        return node is not Picture;
    }
}", @"Friend Class Picture
End Class

Friend Class TestClass
    Private Shared Function IsNotPicture(node As Object) As Boolean
        Return TypeOf node IsNot Picture
    End Function
End Class");
    }

    [Fact]
    public async Task NegatedDeclarationPatternExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    private static int GetLength(object node)
    {
        if (node is not string s)
        {
            return -1;
        }

        return s.Length;
    }
}", @"Friend Class TestClass
    Private Shared Function GetLength(node As Object) As Integer
        Dim s As String = Nothing

        If CSharpImpl.__Assign(s, TryCast(node, String)) Is Nothing Then
            Return -1
        End If

        Return s.Length
    End Function

    Private Class CSharpImpl
        <Obsolete(""Please refactor calling code to use normal Visual Basic assignment"")>
        Shared Function __Assign(Of T)(ByRef target As T, value As T) As T
            target = value
            Return value
        End Function
    End Class
End Class");
    }

    [Fact]
    public async Task RelationalPatternExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    private static bool IsPositive(int i)
    {
        return i is > 0;
    }
}", @"Friend Class TestClass
    Private Shared Function IsPositive(i As Integer) As Boolean
        Return i > 0
    End Function
End Class");
    }

    [Fact]
    public async Task RelationalPatternOnNonValueTypeIsNotConvertedAsync()
    {
        // A plain comparison would drop the type test (late binding on Object) or the HasValue test (lifted Boolean?)
        var convertedCode = await ConvertAsync<CSToVBConversion>(@"class TestClass
{
    private static void IsPositive(object o, int? i)
    {
        bool objectPositive = o is > 0;
        bool nullablePositive = i is > 0;
    }
}");

        Assert.Contains("o is > 0", convertedCode);
        Assert.Contains("i is > 0", convertedCode);
        Assert.DoesNotContain("o > 0", convertedCode);
        Assert.DoesNotContain("i > 0", convertedCode);
    }

    [Fact]
    public async Task ConstantPatternExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    private static bool ValueTypeConstant(int i)
    {
        return i is 5;
    }

    private static bool ObjectConstant(object o)
    {
        return o is 5;
    }

    private static bool StringConstant(string s)
    {
        return s is ""abc"";
    }
}", @"Friend Class TestClass
    Private Shared Function ValueTypeConstant(i As Integer) As Boolean
        Return i = 5
    End Function

    Private Shared Function ObjectConstant(o As Object) As Boolean
        Return Equals(o, 5)
    End Function

    Private Shared Function StringConstant(s As String) As Boolean
        Return Equals(s, ""abc"")
    End Function
End Class");
    }

    [Fact]
    public async Task PatternInsideComparisonKeepsPrecedenceAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    private static bool ConstantPattern(bool flag, int x)
    {
        return flag == x is 5;
    }

    private static bool RelationalPattern(bool flag, int x)
    {
        return flag != x is > 0;
    }

    private static bool NullPattern(bool flag, object o)
    {
        return flag == o is null;
    }

    private static bool LogicalOperator(bool flag, object o)
    {
        return flag && o is not null;
    }
}", @"Friend Class TestClass
    Private Shared Function ConstantPattern(flag As Boolean, x As Integer) As Boolean
        Return flag = (x = 5)
    End Function

    Private Shared Function RelationalPattern(flag As Boolean, x As Integer) As Boolean
        Return flag <> (x > 0)
    End Function

    Private Shared Function NullPattern(flag As Boolean, o As Object) As Boolean
        Return flag = (o Is Nothing)
    End Function

    Private Shared Function LogicalOperator(flag As Boolean, o As Object) As Boolean
        Return flag AndAlso o IsNot Nothing
    End Function
End Class");
    }

    [Fact]
    public async Task NullableConstantPatternIsNotConvertedAsync()
    {
        // "=" lifts to Boolean? (throws when narrowed from Nothing), and Equals compares boxed types (a Long? is never Equals to an Integer constant)
        var convertedCode = await ConvertAsync<CSToVBConversion>(@"class TestClass
{
    private static void NullableConstant(long? l)
    {
        bool isFive = l is 5;
    }
}");

        Assert.Contains("l is 5", convertedCode);
        Assert.DoesNotContain("l = 5", convertedCode);
        Assert.DoesNotContain("Equals(l, 5)", convertedCode);
    }

    [Fact]
    public async Task NaNConstantPatternExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    private static bool DoubleIsNaN(double d)
    {
        return d is double.NaN;
    }

    private static bool SingleIsNaN(float f)
    {
        return f is not float.NaN;
    }

    private static bool ObjectIsNaN(object o)
    {
        return o is double.NaN;
    }
}", @"Friend Class TestClass
    Private Shared Function DoubleIsNaN(d As Double) As Boolean
        Return Double.IsNaN(d)
    End Function

    Private Shared Function SingleIsNaN(f As Single) As Boolean
        Return Not Single.IsNaN(f)
    End Function

    Private Shared Function ObjectIsNaN(o As Object) As Boolean
        Return Equals(o, Double.NaN)
    End Function
End Class");
    }

    [Fact]
    public async Task NullablePatternAgainstNullAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    private static bool IsNull(int? i)
    {
        return i is null;
    }

    private static bool IsNotNull(int? i)
    {
        return i is not null;
    }
}", @"Friend Class TestClass
    Private Shared Function IsNull(i As Integer?) As Boolean
        Return i Is Nothing
    End Function

    Private Shared Function IsNotNull(i As Integer?) As Boolean
        Return i IsNot Nothing
    End Function
End Class");
    }

    [Fact]
    public async Task ImplicitObjectCreationExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System.Text;

class TestClass
{
    private StringBuilder builder = new(16);
}", @"Imports System.Text

Friend Class TestClass
    Private builder As StringBuilder = New StringBuilder(16)
End Class");
    }

    [Fact]
    public async Task TupleElementNamesAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;
using System.Collections.Generic;

public class TestClass
{
    private (int count, string name) _pair;
    private List<(string key, int value)> _entries = new List<(string key, int value)>();

    public (bool ok, string text) Fail() { return (ok: false, text: ""error""); }

    public (int count, (string first, string last) person)? Find((int min, int max) range, (int, string label) mixed)
    {
        var literal = (count: range.min, name: mixed.label);
        (int count, string @string) keyword = (1, ""a"");
        Func<(int x, int y), int> sum = point => point.x + point.y;
        _entries.Add((key: ""k"", value: literal.count));
        var items = new[] { (A: 1, B: ""x"") };
        Func<int, int> first = i => items[i].A;
        object boxed = literal;
        var cast = ((int count, string name))boxed;
        var empty = default((int a, int b));
        (int a, int b)[] pairs = new (int a, int b)[1];
        var inferred = (range.min, mixed.label);
        (int a, int A, int rest, int item1, int item5) invalid = (a: 1, A: 2, 3, item1: 4, 5);
        invalid.A = invalid.a + invalid.rest + invalid.item5;
        return (keyword.count + _pair.count, (first: literal.name, last: keyword.@string));
    }
}", @"Imports System
Imports System.Collections.Generic

Public Class TestClass
    Private _pair As (count As Integer, name As String)
    Private _entries As List(Of (key As String, value As Integer)) = New List(Of (key As String, value As Integer))()

    Public Function Fail() As (ok As Boolean, text As String)
        Return (ok:=False, text:=""error"")
    End Function

    Public Function Find(range As (min As Integer, max As Integer), mixed As (Integer, label As String)) As (count As Integer, person As (first As String, last As String))?
        Dim literal = (count:=range.min, name:=mixed.label)
        Dim keyword As (count As Integer, [string] As String) = (1, ""a"")
        Dim sum As Func(Of (x As Integer, y As Integer), Integer) = Function(point) point.x + point.y
        _entries.Add((key:=""k"", value:=literal.count))
        Dim items = {(A:=1, B:=""x"")}
        Dim first As Func(Of Integer, Integer) = Function(i) items(i).A
        Dim boxed As Object = literal
        Dim cast = CType(boxed, (count As Integer, name As String))
        Dim empty = DirectCast(Nothing, (a As Integer, b As Integer))
        Dim pairs = New(a As Integer, b As Integer)(0) {}
        Dim inferred = (range.min, mixed.label)
        Dim invalid As (Integer, Integer, Integer, Integer, item5 As Integer) = (1, 2, 3, 4, 5)
        invalid.Item2 = invalid.Item1 + invalid.Item3 + invalid.item5
        Return (keyword.count + _pair.count, (first:=literal.name, last:=keyword.string))
    End Function
End Class");
    }

    [Fact]
    public async Task DeclarationExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System.Collections.Generic;

class TestClass
{
    private static bool Do()
    {
        var d = new Dictionary<string, string>();
        return d.TryGetValue("""", out var output);
    }
}", @"Imports System.Collections.Generic

Friend Class TestClass
    Private Shared Function [Do]() As Boolean
        Dim d = New Dictionary(Of String, String)()
        Dim output As String = Nothing
        Return d.TryGetValue("""", output)
    End Function
End Class",hasLineCommentConversionIssue:true);
    }
 
    [Fact]
    public async Task ThrowExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;

class TestClass
{
    void TestMethod(string str)
    {
        bool result = (str == """") ? throw new Exception(""empty"") : false;
    }
}", @"Imports System

Friend Class TestClass
    Private Sub TestMethod(str As String)
        Dim result As Boolean = If(Equals(str, """"), CSharpImpl.__Throw(Of Boolean)(New Exception(""empty"")), False)
    End Sub

    Private Class CSharpImpl
        <Obsolete(""Please refactor calling code to use normal throw statements"")>
        Shared Function __Throw(Of T)(ByVal e As Exception) As T
            Throw e
        End Function
    End Class
End Class");
    }

    [Fact]
    public async Task DoNotGenerateSeveralThrowExpression_ObsoleteAndExceptionShouldBeFullQualifiedAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    void TestMethod(string str) {
        bool result = (str == """") ? throw new System.Exception(""empty"") : false;
    }
}
class TestClass2 { }",
            @"Friend Class TestClass
    Private Sub TestMethod(str As String)
        Dim result As Boolean = If(Equals(str, """"), CSharpImpl.__Throw(Of Boolean)(New System.Exception(""empty"")), False)
    End Sub

    Private Class CSharpImpl
        <System.Obsolete(""Please refactor calling code to use normal throw statements"")>
        Shared Function __Throw(Of T)(ByVal e As System.Exception) As T
            Throw e
        End Function
    End Class
End Class

Friend Class TestClass2
End Class",
            conversionOptions: EmptyNamespaceOptionStrictOff);
    }

    [Fact]
    public async Task NameOfEventAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;
using System.ComponentModel;

class BaseClass
{
    public event EventHandler BaseChanged;
}

class TestClass : BaseClass
{
    public event EventHandler Changed;
    public static event EventHandler StaticChanged;
    public event EventHandler Custom { add { } remove { } }
    public string Name = nameof(Changed);

    [Description(nameof(Changed))]
    void TestMethod(TestClass other)
    {
        string names = nameof(other.Changed) + nameof(StaticChanged) + nameof(TestClass.StaticChanged) + nameof(BaseChanged) + nameof(Custom);
    }
}", @"Imports System
Imports System.ComponentModel

Friend Class BaseClass
    Public Event BaseChanged As EventHandler
End Class

Friend Class TestClass
    Inherits BaseClass
    Public Event Changed As EventHandler
    Public Shared Event StaticChanged As EventHandler
    Public Custom Event Custom As EventHandler
        AddHandler(value As EventHandler)
        End AddHandler
        RemoveHandler(value As EventHandler)
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
        End RaiseEvent
    End Event
    Public Name As String = NameOf(Changed)

    <Description(NameOf(Changed))>
    Private Sub TestMethod(other As TestClass)
        Dim names = NameOf(other.Changed) & NameOf(StaticChanged) & NameOf(StaticChanged) & NameOf(BaseChanged) & NameOf(Custom)
    End Sub
End Class");
    }

    [Fact]
    public async Task EventAsValueAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;

class TestClass
{
    public event EventHandler Changed;

    void TestMethod()
    {
        EventHandler handler = Changed;
        bool hasHandlers = Changed != null;
        Changed?.Invoke(this, EventArgs.Empty);
        Changed += (s, e) => { };
    }
}", @"Imports System

Friend Class TestClass
    Public Event Changed As EventHandler

    Private Sub TestMethod()
        Dim handler = ChangedEvent
        Dim hasHandlers = ChangedEvent IsNot Nothing
        RaiseEvent Changed(Me, EventArgs.Empty)
        AddHandler Changed, Sub(s, e)
                            End Sub
    End Sub
End Class");
    }

    [Fact]
    public async Task NameOfAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    private string n = nameof(TestMethod);

    private void TestMethod()
    {
    }
}", @"Friend Class TestClass
    Private n As String = NameOf(TestMethod)

    Private Sub TestMethod()
    End Sub
End Class");
    }

    [Fact]
    public async Task NameOfContainingTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;
using System.Collections.Generic;

class Style
{
    public int Length = nameof(Style).Length;
    public string Upper = nameof(Style).ToUpper().Trim();
    public int Wrapped = Wrap(nameof(Style)).Length;
    public int Generic = nameof(List<int>).Length;
    public int Interpolated = $""{nameof(Style)}"".Length;

    static string Wrap(string s) => s;

    void TestMethod(Style style)
    {
        string name = nameof(Style) + nameof(style) + nameof(Math) + nameof(Math.PI);
        int lengths = Math.Max(nameof(Length).Length, nameof(TestMethod).Length);
    }
}", @"Imports System
Imports System.Collections.Generic

Friend Class Style
    Public Length As Integer = NameOf(Style).Length
    Public Upper As String = NameOf(Style).ToUpper().Trim()
    Public Wrapped As Integer = Wrap(NameOf(Style)).Length
    Public Generic As Integer = NameOf(List(Of Integer)).Length
    Public Interpolated As Integer = $""{NameOf(Style)}"".Length

    Private Shared Function Wrap(s As String) As String
        Return s
    End Function

    Private Sub TestMethod(style As Style)
        Dim name = NameOf(Style) & NameOf(style) & NameOf(Math) & NameOf(Math.PI)
        Dim lengths = Math.Max(NameOf(Style.Length).Length, NameOf(TestMethod).Length)
    End Sub
End Class");
    }

    [Fact]
    public async Task NameOfAliasAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using Builder = System.Text.StringBuilder;

public class TestClass
{
    public string TestMethod()
    {
        return nameof(Builder) + nameof(Builder).ToUpper();
    }
}", @"Imports Builder = System.Text.StringBuilder

Public Class TestClass
    Public Function TestMethod() As String
        Return NameOf(Builder) & NameOf(Builder).ToUpper()
    End Function
End Class");
    }

    [Fact]
    public async Task NameOfMemberBeforeLocalDifferingOnlyByCaseAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public class TestClass
{
    protected string Name { get; set; }

    public string TestMethod()
    {
        string key = nameof(Name).ToLower();
        string name = key + ""1"";
        return name;
    }
}", @"Public Class TestClass
    Protected Property Name As String

    Public Function TestMethod() As String
        Dim key As String = NameOf(TestClass.Name).ToLower()
        Dim name = key & ""1""
        Return name
    End Function
End Class");
    }

    [Fact]
    public async Task NameOfPublicMemberOfPrivateBaseClassBeforeLocalNamedLikeTheTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public class TestClass
{
    private class Base
    {
        public string Name;
    }

    private class Item : Base
    {
        public string TestMethod()
        {
            string key = nameof(Name);
            string item = ""i"";
            return key + item;
        }
    }
}", @"Public Class TestClass
    Private Class Base
        Public Name As String
    End Class

    Private Class Item
        Inherits Base
        Public Function TestMethod() As String
            Dim key = NameOf(Name)
            Dim item = ""i""
            Return key & item
        End Function
    End Class
End Class");
    }

    [Fact]
    public async Task CallOfDelegateNamedNameOfKeepsCastAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;

public class TestClass
{
    public int TestMethod(Func<object, string> nameof, double price)
    {
        return nameof((int)price).Length;
    }
}", @"Imports System

Public Class TestClass
    Public Function TestMethod([nameof] As Func(Of Object, String), price As Double) As Integer
        Return [nameof](Math.Truncate(price)).Length
    End Function
End Class");
    }

    [Fact]
    public async Task NameOfMemberOfInstanceMemberAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public class Font
{
    public int Size;
}

public class Base
{
    protected Font Inherited { get; set; }
    protected internal Font Shared { get; set; }
    protected void Run() { }
}

public class Style : Base
{
    public Font Font;
    public static Font Default;

    public string TestMethod(Style other)
    {
        return nameof(Font.Size).ToUpper() + nameof(other.Font.Size).ToUpper() + nameof(Default.Size).ToUpper()
            + nameof(Inherited.Size).ToUpper() + nameof(Inherited).ToUpper() + nameof(Inherited) + nameof(Shared) + nameof(Run).ToUpper();
    }
}", @"Public Class Font
    Public Size As Integer
End Class

Public Class Base
    Protected Property Inherited As Font
    Protected Friend Property [Shared] As Font
    Protected Sub Run()
    End Sub
End Class

Public Class Style
    Inherits Base
    Public Font As Font
    Public Shared [Default] As Font

    Public Function TestMethod(other As Style) As String
        Return NameOf(Font.Size).ToUpper() & NameOf(other.Font.Size).ToUpper() & NameOf([Default].Size).ToUpper() & NameOf(Inherited.Size).ToUpper() & NameOf(Style.Inherited).ToUpper() & NameOf(Style.Inherited) & NameOf(Base.Shared) & NameOf(Run).ToUpper()
    End Function
End Class");
    }

    [Fact]
    public async Task NullCoalescingExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod(string str)
    {
        Console.WriteLine(str ?? ""<null>"");
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(str As String)
        Console.WriteLine(If(str, ""<null>""))
    End Sub
End Class

1 source compilation errors:
CS0103: The name 'Console' does not exist in the current context");
    }

    [Fact]
    public async Task CoalescingExpression_AssignmentAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    string prop;
    string prop2;
    string Property {
        get {
            var z = (() => 3)();
            return this.prop ?? (this.prop2 = CreateProperty());
        }
    }
    string CreateProperty() {
        return """";
    }
}",
            @"Friend Class TestClass
    Private prop As String
    Private prop2 As String
    Private ReadOnly Property [Property] As String
        Get
            Dim z = (Function() 3)()
            Return If(prop, Function()
                                prop2 = CreateProperty()
                                Return prop2
                            End Function())
        End Get
    End Property
    Private Function CreateProperty() As String
        Return """"
    End Function
End Class

1 source compilation errors:
CS0149: Method name expected");
    }

    [Fact]
    public async Task MemberAccessAndInvocationExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod(string str)
    {
        int length;
        length = str.Length;
        Console.WriteLine(""Test"" + length);
        Console.ReadKey();
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(str As String)
        Dim length As Integer
        length = str.Length
        Console.WriteLine(""Test"" & length.ToString())
        Console.ReadKey()
    End Sub
End Class

1 source compilation errors:
CS0103: The name 'Console' does not exist in the current context");
    }

    [Fact]
    public async Task CallInvokeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod(string str)
    {
        Dispatcher.Invoke(new Action(() => Console.WriteLine(1)));
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(str As String)
        Dispatcher.Invoke(New Action(Function() Console.WriteLine(1)))
    End Sub
End Class

2 source compilation errors:
CS0103: The name 'Dispatcher' does not exist in the current context
CS0246: The type or namespace name 'Action' could not be found (are you missing a using directive or an assembly reference?)
2 target compilation errors:
BC30451: 'Dispatcher' is not declared. It may be inaccessible due to its protection level.
BC30491: Expression does not produce a value.");
    }

    [Fact]
    public async Task ShiftOperatorsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public class Test
{
    public static void Main()
    {
        int y = 1;
        y <<= 1;
        y >>= 1;
        y = y << 1;
        y = y >> 1;
	}
}", @"Public Class Test
    Public Shared Sub Main()
        Dim y = 1
        y <<= 1
        y >>= 1
        y = y << 1
        y = y >> 1
    End Sub
End Class");
    }

    [Fact]
    public async Task CoalesceAssignmentAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;
using System.Collections.Generic;
using System.Threading.Tasks;

public static class Cache<T>
{
    public static T Instance;
}

public class Settings
{
    private static string _path;
    private string _name;
    private string _other;
    private int? _count;
    private Settings _parent;
    private readonly string[] _items = new string[2];
    private List<int> _list;

    public object State { get; set; }

    public string Name => _name ??= ""default"";

    public string Other { get => _other; set => _other ??= value; }

    public static void SetPath() { _path ??= ""default""; }

    public void Fill(string local, int index)
    {
        local ??= ""none"";
        _name ??= local;
        _parent._name ??= _name;
        this._count ??= 0;
        _items[0] ??= local;
        _items[index] ??= local;
        State ??= new object();
        Cache<string>.Instance ??= local;
        _name ??= _other ??= ""both"";
        Action reset = () => _name ??= ""reset"";
        Func<string, string> pick = s => _name ??= s;
        reset();
        int count = _count ??= 3;
    }

    public void Init() => _list ??= new List<int>();

    public async Task InitAsync() => State ??= await Task.FromResult(new object());

    public string GetName() { return _name ??= ""name""; }

    public int GetCount(int value) { return _count ??= value; }

    public int? GetNullableCount(int? value) { return _count ??= value; }
}", @"Imports System
Imports System.Collections.Generic
Imports System.Threading.Tasks

Public NotInheritable Class Cache(Of T)
    Public Shared Instance As T
End Class

Public Class Settings
    Private Shared _path As String
    Private _name As String
    Private _other As String
    Private _count As Integer?
    Private _parent As Settings
    Private ReadOnly _items As String() = New String(1) {}
    Private _list As List(Of Integer)

    Public Property State As Object

    Public ReadOnly Property Name As String
        Get
            Return If(_name, CSharpImpl.__Assign(_name, ""default""))
        End Get
    End Property

    Public Property Other As String
        Get
            Return _other
        End Get
        Set(value As String)
            If _other Is Nothing Then _other = value
        End Set
    End Property

    Public Shared Sub SetPath()
        If _path Is Nothing Then _path = ""default""
    End Sub

    Public Sub Fill(local As String, index As Integer)
        If local Is Nothing Then local = ""none""
        If _name Is Nothing Then _name = local
        If _parent._name Is Nothing Then _parent._name = _name
        If _count Is Nothing Then _count = 0
        If _items(0) Is Nothing Then _items(0) = local
        If _items(index) Is Nothing Then _items(index) = local
        If State Is Nothing Then State = New Object()
        If Cache(Of String).Instance Is Nothing Then Cache(Of String).Instance = local
        If _name Is Nothing Then _name = If(_other, CSharpImpl.__Assign(_other, ""both""))
        Dim reset As Action = Sub()
                                  If _name Is Nothing Then _name = ""reset""
                              End Sub
        Dim pick As Func(Of String, String) = Function(s) If(_name, CSharpImpl.__Assign(_name, s))
        reset()
        Dim count = If(_count, CSharpImpl.__Assign(_count, 3).Value)
    End Sub

    Public Sub Init()
        If _list Is Nothing Then _list = New List(Of Integer)()
    End Sub

    Public Async Function InitAsync() As Task
        If State Is Nothing Then State = Await Task.FromResult(New Object())
    End Function

    Public Function GetName() As String
        Return If(_name, CSharpImpl.__Assign(_name, ""name""))
    End Function

    Public Function GetCount(value As Integer) As Integer
        Return If(_count, CSharpImpl.__Assign(_count, value).Value)
    End Function

    Public Function GetNullableCount(value As Integer?) As Integer?
        Return If(_count, CSharpImpl.__Assign(_count, value))
    End Function

    Private Class CSharpImpl
        <Obsolete(""Please refactor calling code to use normal Visual Basic assignment"")>
        Shared Function __Assign(Of T)(ByRef target As T, value As T) As T
            target = value
            Return value
        End Function
    End Class
End Class");
    }

    [Fact]
    public async Task CoalesceAssignmentToTargetWithSideEffectsIsNotConvertedAsync()
    {
        var convertedCode = await ConvertAsync<CSToVBConversion>(@"public class Settings
{
    private readonly string[] _items = new string[2];
    private int _next;

    public Settings Parent { get; set; }
    public string Name { get; set; }

    private int Next() { return _next++; }

    public void Fill()
    {
        _items[Next()] ??= ""item"";
        Parent.Name ??= ""name"";
    }

    public string GetName() { return Name ??= ""name""; }
}");

        Assert.Contains("A ??= whose target may have side effects is not supported", convertedCode);
        Assert.Contains("A ??= on a property or indexer whose value is used is not supported", convertedCode);
        Assert.DoesNotContain("Is Nothing Then", convertedCode);
        Assert.DoesNotContain("__Assign", convertedCode);
    }

    [Fact]
    public async Task CompoundAssignmentTestAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class TestClass {
    void TestMethod() {
        int x = 10;
        x *= 3;
        x /= 3;
    }
}",
            @"Public Class TestClass
    Private Sub TestMethod()
        Dim x = 10
        x *= 3
        x /= 3
    End Sub
End Class");
    }

    [Fact]
    public async Task ElvisOperatorExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod(string str)
    {
        int length = str?.Length ?? -1;
        Console.WriteLine(length);
        Console.ReadKey();
        string redirectUri = context.OwinContext.Authentication?.AuthenticationResponseChallenge?.Properties?.RedirectUri;
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(str As String)
        Dim length = If(str?.Length, -1)
        Console.WriteLine(length)
        Console.ReadKey()
        Dim redirectUri As String = context.OwinContext.Authentication?.AuthenticationResponseChallenge?.Properties?.RedirectUri
    End Sub
End Class

2 source compilation errors:
CS0103: The name 'Console' does not exist in the current context
CS0103: The name 'context' does not exist in the current context
1 target compilation errors:
BC30451: 'context' is not declared. It may be inaccessible due to its protection level.");
    }

    [Fact]
    public async Task ObjectInitializerExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"
class StudentName
{
    public string LastName, FirstName;
}

class TestClass
{
    void TestMethod(string str)
    {
        StudentName student2 = new StudentName {
            FirstName = ""Craig"",
            LastName = ""Playstead"",
        };
    }
}", @"
Friend Class StudentName
    Public LastName, FirstName As String
End Class

Friend Class TestClass
    Private Sub TestMethod(str As String)
        Dim student2 As StudentName = New StudentName With {
            .FirstName = ""Craig"",
            .LastName = ""Playstead""
        }
    End Sub
End Class");
    }

    [Fact]
    public async Task AnonymousTypeFieldsAreKeysAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public class C {
    public object Run(int x) {
        return new { x, Name = ""a"" };
    }
}", @"Public Class C
    Public Function Run(x As Integer) As Object
        Return New With {Key x,
Key .Name = ""a""
        }
    End Function
End Class");
    }

    [Fact]
    public async Task AnonymousTypeFieldNamedAfterItsValueStaysAKeyAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public class Movie {
    public string Title { get; set; }
    public object Run(Movie m) {
        return new { Title = m.Title, Other = m.Title };
    }
    public object RunLowerCase(Movie m) {
        return new { title = m.Title };
    }
    public int Size() { return 0; }
    public object RunConditional(Movie m) {
        return new { Title = m?.Title };
    }
    public object RunGroup(Movie[] movies) {
        return from m in movies group m by m.Title into g select new { Title = g.Key, Key = g.Key };
    }
    public object RunCall(System.Collections.Generic.List<int> list) {
        return new { Count = list.Count, Size = Size() };
    }
}", @"Public Class Movie
    Public Property Title As String
    Public Function Run(m As Movie) As Object
        Return New With {Key m.Title,
Key .Other = m.Title
        }
    End Function
    Public Function RunLowerCase(m As Movie) As Object
        Return New With {
            Key .title = m.Title
        }
    End Function
    Public Function Size() As Integer
        Return 0
    End Function
    Public Function RunConditional(m As Movie) As Object
        Return New With {
            Key .Title = m?.Title
        }
    End Function
    Public Function RunGroup(movies As Movie()) As Object
        Return From m In movies Group m By __groupByKey1__ = m.Title Into g = Group Select New With {
            Key .Title = __groupByKey1__, Key .Key = __groupByKey1__
        }
    End Function
    Public Function RunCall(list As List(Of Integer)) As Object
        Return New With {Key list.Count,
            Key .Size = Size()
        }
    End Function
End Class

1 source compilation errors:
CS1935: Could not find an implementation of the query pattern for source type 'Movie[]'.  'GroupBy' not found.  Are you missing required assembly references or a using directive for 'System.Linq'?");
    }

    [Fact]
    public async Task ObjectInitializerExpression2Async()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    void TestMethod(string str)
    {
        var student2 = new {
            FirstName = ""Craig"",
            LastName = ""Playstead"",
        };
    }
}", @"Friend Class TestClass
    Private Sub TestMethod(str As String)
        Dim student2 = New With {
            Key .FirstName = ""Craig"",
            Key .LastName = ""Playstead""
        }
    End Sub
End Class");
    }

    [Fact]
    public async Task ObjectInitializerExpressionReferencingOtherPropertyAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Imports System.Drawing

Public Class VisualBasicClass
    Public Sub M()
        Dim Shape = New Point() With {
            .X = 1,
            .Y = .X
        }
    End Sub
End Class", @"using System.Drawing;

public partial class VisualBasicClass
{
    public void M()
    {
        Point @init = new Point();
        var Shape = (@init.X = 1, @init.Y = @init.X, @init).@init;
    }
}");
    }

    [Fact]
    public async Task AdvancedObjectInitializerExpressionReferencingOtherPropertyAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Imports System.Drawing

Public Class VisualBasicClass
    Public Sub M()
        Dim Shape = New Rectangle() With {
            .X = 1,
            .Y = .X + 10,
            .Width = .X + .Y,
            .Height = System.Math.Max(.Width, .Y)
        }
    End Sub
End Class", @"using System;
using System.Drawing;

public partial class VisualBasicClass
{
    public void M()
    {
        Rectangle @init = new Rectangle();
        var Shape = (@init.X = 1, @init.Y = @init.X + 10, @init.Width = @init.X + @init.Y, @init.Height = Math.Max(@init.Width, @init.Y), @init).@init;
    }
}");
    }

    [Fact]
    public async Task ObjectInitializerExpression3Async()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System.Collections.Generic;

internal class SomeSettings
{
    public IList<object> Converters { get; set; }
}

internal class Converter
{
    public static readonly SomeSettings Settings = new SomeSettings
    {
        Converters = {},
    };
}", @"Imports System.Collections.Generic

Friend Class SomeSettings
    Public Property Converters As IList(Of Object)
End Class

Friend Class Converter
    Public Shared ReadOnly Settings As SomeSettings = New SomeSettings With {
    .Converters = {}
}
End Class");
    }

    [Fact]
    public async Task ThisMemberAccessExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    private int member;

    void TestMethod()
    {
        this.member = 0;
    }
}", @"Friend Class TestClass
    Private member As Integer

    Private Sub TestMethod()
        member = 0
    End Sub
End Class");
    }

    [Fact]
    public async Task BaseMemberAccessExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class BaseTestClass
{
    public int member;
}

class TestClass : BaseTestClass
{
    void TestMethod()
    {
        base.member = 0;
    }
}", @"Friend Class BaseTestClass
    Public member As Integer
End Class

Friend Class TestClass
    Inherits BaseTestClass
    Private Sub TestMethod()
        member = 0
    End Sub
End Class");
    }

    [Fact]
    public async Task ReferenceTypeComparisonAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public static bool AreTwoObjectsReferenceEqual()
{
    return new object() == new object();
}", @"Public Shared Function AreTwoObjectsReferenceEqual() As Boolean
    Return New Object() Is New Object()
End Function");
    }

    [Fact]
    public async Task TupleTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public interface ILanguageConversion
{
    IReadOnlyCollection<(string, string)> GetProjectTypeGuidMappings();
    IEnumerable<(string, string)> GetProjectFileReplacementRegexes();
}", @"Public Interface ILanguageConversion
    Function GetProjectTypeGuidMappings() As IReadOnlyCollection(Of (String, String))
    Function GetProjectFileReplacementRegexes() As IEnumerable(Of (String, String))
End Interface

2 source compilation errors:
CS0246: The type or namespace name 'IReadOnlyCollection<>' could not be found (are you missing a using directive or an assembly reference?)
CS0246: The type or namespace name 'IEnumerable<>' could not be found (are you missing a using directive or an assembly reference?)");
    }

    [Fact]
    public async Task ValueTupleTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;
using System.Collections.Generic;

namespace PreHOPL
{
    static class Program
    {
        private static readonly Dictionary<string, ValueTuple<int, Delegate>> dict =
            new Dictionary<string, ValueTuple<int, Delegate>>()
        {
            [""SAY""] =  (1, (Action<string>)System.Console.WriteLine)
        };
        private static void Main(string[] args)
        {
            dict[""SAY""].Item2.DynamicInvoke(""Hello World!"");
        }
    }
}", @"Imports System
Imports System.Collections.Generic

Namespace PreHOPL
    Friend Module Program
        Private ReadOnly dict As Dictionary(Of String, ValueTuple(Of Integer, [Delegate])) = New Dictionary(Of String, ValueTuple(Of Integer, [Delegate]))() From {
{""SAY"", (1, CType(AddressOf Console.WriteLine, Action(Of String)))}
}
        Friend Sub Main(args As String())
            dict(""SAY"").Item2.DynamicInvoke(""Hello World!"")
        End Sub
    End Module
End Namespace");
    }

    [Fact]
    public async Task CreateValueTupleTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"(double Sum, int Count) t2 = (4.5, 3);",
            @"Dim t2 As (Sum As Double, Count As Integer) = (4.5, 3)"
        );
    }

    [Fact]
    public async Task DelegateExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{

    private static Action<int> m_Event1 = delegate { };

    void TestMethod()
    {
        var test = delegate(int a) { return a * 2 };

        test(3);
    }
}", @"Friend Class TestClass

    Private Shared m_Event1 As Action(Of Integer) = Sub()
                                                    End Sub

    Private Sub TestMethod()
        Dim test = Function(a As Integer) a * 2

        test(3)
    End Sub
End Class

2 source compilation errors:
CS0246: The type or namespace name 'Action<>' could not be found (are you missing a using directive or an assembly reference?)
CS1002: ; expected");
    }

    [Fact]
    public async Task ExpressionSubAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;

static class Program
{
    private static void Main(string[] args)
    {
        Action<string> x = (Action<string>)(_ => Environment.Exit(0));
    }
}", @"Imports System

Friend Module Program
    Friend Sub Main(args As String())
        Dim x As Action(Of String) = Sub(__) Environment.Exit(0)
    End Sub
End Module");
    }

    [Fact]
    public async Task LambdaBodyExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;

class TestClass
{
    void TestMethod()
    {
        Func<int, int> test = a => { return a * 2; };
        Func<int, int, int> test2 = (a, b) => { if (b > 0) return a / b; return 0; };
        Func<int, int, int> test3 = (a, b) => a % b;

        test(3);
    }
}", @"Imports System

Friend Class TestClass
    Private Sub TestMethod()
        Dim test As Func(Of Integer, Integer) = Function(a) a * 2
        Dim test2 As Func(Of Integer, Integer, Integer) = Function(a, b)
                                                              If b > 0 Then Return a / b
                                                              Return 0
                                                          End Function
        Dim test3 As Func(Of Integer, Integer, Integer) = Function(a, b) a Mod b

        test(3)
    End Sub
End Class");
    }

    [Fact]
    public async Task LambdaBodySubExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;
using System.Collections.Generic;

class TestClass
{
    void TestMethod()
    {
        new List<int>().ForEach(x => Console.WriteLine(x));
    }
}", @"Imports System
Imports System.Collections.Generic

Friend Class TestClass
    Private Sub TestMethod()
        Call New List(Of Integer)().ForEach(Sub(x) Console.WriteLine(x))
    End Sub
End Class");
    }

    [Fact]
    public async Task AwaitAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class TestClass
{
    Task<int> SomeAsyncMethod()
    {
        return Task.FromResult(0);
    }

    async void TestMethod()
    {
        int result = await SomeAsyncMethod();
        Console.WriteLine(result);
    }
}", @"Friend Class TestClass
    Private Function SomeAsyncMethod() As Task(Of Integer)
        Return Task.FromResult(0)
    End Function

    Private Async Sub TestMethod()
        Dim result As Integer = Await SomeAsyncMethod()
        Console.WriteLine(result)
    End Sub
End Class

3 source compilation errors:
CS0246: The type or namespace name 'Task<>' could not be found (are you missing a using directive or an assembly reference?)
CS0103: The name 'Task' does not exist in the current context
CS0103: The name 'Console' does not exist in the current context");
    }

    [Fact]
    public async Task Linq1Async()
    {
        await TestConversionCSharpToVisualBasicAsync(@"static void SimpleQuery()
{
    int[] numbers = { 7, 9, 5, 3, 6 };

    var res = from n in numbers
                where n > 5
                select n;

    foreach (var n in res)
        Console.WriteLine(n);
}",
            @"Private Shared Sub SimpleQuery()
    Dim numbers = {7, 9, 5, 3, 6}

    Dim res = From n In numbers Where n > 5 Select n

    For Each n In res
        Console.WriteLine(n)
    Next
End Sub");
    }

    [Fact]
    public async Task Linq2Async()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public static void Linq40()
    {
        int[] numbers = { 5, 4, 1, 3, 9, 8, 6, 7, 2, 0 };

        var numberGroups =
            from n in numbers
            group n by n % 5 into g
            select new {
                Remainder = g.Key,
                Numbers = g
            };

        foreach (var g in numberGroups)
        {
            Console.WriteLine($""Numbers with a remainder of {g.Remainder} when divided by 5:"");
            foreach (var n in g.Numbers)
            {
                Console.WriteLine(n);
            }
        }
    }",
            @"Public Shared Sub Linq40()
    Dim numbers = {5, 4, 1, 3, 9, 8, 6, 7, 2, 0}

    Dim numberGroups = From n In numbers Group n By __groupByKey1__ = n Mod 5 Into g = Group Select New With {
Key .Remainder = __groupByKey1__,
Key .Numbers = g
}

    For Each g In numberGroups
        Console.WriteLine($""Numbers with a remainder of {g.Remainder} when divided by 5:"")
        For Each n In g.Numbers
            Console.WriteLine(n)
        Next
    Next
End Sub");
    }

    [Fact]
    public async Task Linq3Async()
    {
        await TestConversionCSharpToVisualBasicAsync(@"class Product {
    public string Category;
    public string ProductName;
}

class Test {
    public void Linq102()
    {
        string[] categories = new string[]{
            ""Beverages"",
            ""Condiments"",
            ""Vegetables"",
            ""Dairy Products"",
            ""Seafood"" };

            Product[] products = GetProductList();

            var q =
                from c in categories
                join p in products on c equals p.Category
                select new {
                    Category = c, p.ProductName
                };

        foreach (var v in q)
        {
            Console.WriteLine($""{v.ProductName}: {v.Category}"");
        }
    }
}",
            @"Friend Class Product
    Public Category As String
    Public ProductName As String
End Class

Friend Class Test
    Public Sub Linq102()
        Dim categories = New String() {""Beverages"", ""Condiments"", ""Vegetables"", ""Dairy Products"", ""Seafood""}

        Dim products As Product() = GetProductList()

        Dim q = From c In categories Join p In products On c Equals p.Category Select New With {
Key .Category = c, Key p.ProductName
}

        For Each v In q
            Console.WriteLine($""{v.ProductName}: {v.Category}"")
        Next
    End Sub
End Class

3 source compilation errors:
CS0103: The name 'GetProductList' does not exist in the current context
CS1935: Could not find an implementation of the query pattern for source type 'string[]'.  'Join' not found.  Are you missing required assembly references or a using directive for 'System.Linq'?
CS0103: The name 'Console' does not exist in the current context
1 target compilation errors:
BC30451: 'GetProductList' is not declared. It may be inaccessible due to its protection level.");
    }

    [Fact]
    public async Task Linq4Async()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public void Linq103()
{
    string[] categories = new string[]{
        ""Beverages"",
        ""Condiments"",
        ""Vegetables"",
        ""Dairy Products"",
        ""Seafood"" };

        var products = GetProductList();

        var q =
            from c in categories
            join p in products on c equals p.Category into ps
            select new {
                Category = c,
                Products = ps
            };

    foreach (var v in q)
    {
        Console.WriteLine(v.Category + "":"");
        foreach (var p in v.Products)
        {
            Console.WriteLine(""   "" + p.ProductName);
        }
    }
}", @"Public Sub Linq103()
    Dim categories = New String() {""Beverages"", ""Condiments"", ""Vegetables"", ""Dairy Products"", ""Seafood""}

    Dim products = GetProductList()

    Dim q = From c In categories Group Join p In products On c Equals p.Category Into ps = Group Select New With {
Key .Category = c,
Key .Products = ps
}

    For Each v In q
        Console.WriteLine(v.Category.ToString() & "":"")
        For Each p In v.Products
            Console.WriteLine(""   "" & p.ProductName.ToString())
        Next
    Next
End Sub

1 source compilation errors:
CS0103: The name 'GetProductList' does not exist in the current context
3 target compilation errors:
BC30451: 'GetProductList' is not declared. It may be inaccessible due to its protection level.
BC36593: Expression of type '?' is not queryable. Make sure you are not missing an assembly reference and/or namespace import for the LINQ provider.
BC32023: Expression is of type '?', which is not a collection type.");
    }

    [Fact]
    public async Task MultilineSubExpressionWithSingleStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class TestClass : System.Collections.ObjectModel.ObservableCollection<string> {
    public TestClass() {
        PropertyChanged += (o, e) => {
            if (e.PropertyName == ""AnyProperty"") {
                Add(""changed"");
            } else
                RemoveAt(0);
        };
    }
}",
            @"Public Class TestClass
    Inherits ObjectModel.ObservableCollection(Of String)
    Public Sub New()
        AddHandler PropertyChanged, Sub(o, e)
                                        If Equals(e.PropertyName, ""AnyProperty"") Then
                                            Add(""changed"")
                                        Else
                                            RemoveAt(0)
                                        End If
                                    End Sub
    End Sub
End Class");
    }

    [Fact]
    public async Task MultilineFunctionExpressionWithSingleStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public class TestClass {
    Func<object, string> create = o => {
        if(o is TestClass)
            return ""first"";
        else
            return ""second"";
    };
    public TestClass() {
        string str = create(this);
    }
}",
            @"Imports System

Public Class TestClass
    Private create As Func(Of Object, String) = Function(o)
                                                    If TypeOf o Is TestClass Then
                                                        Return ""first""
                                                    Else
                                                        Return ""second""
                                                    End If
                                                End Function
    Public Sub New()
        Dim str = create(Me)
    End Sub
End Class");
    }

    [Fact]
    public async Task PrefixUnaryExpression_SingleLineFunctionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class TestClass {
    public TestClass() {
        System.Func<string, bool> func = o => !string.IsNullOrEmpty(""test"");
    }
}",
            @"Public Class TestClass
    Public Sub New()
        Dim func As Func(Of String, Boolean) = Function(o) Not String.IsNullOrEmpty(""test"")
    End Sub
End Class");
    }

    [Fact]
    public async Task Issue486_MustCastForTernaryAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class WhyWeNeedToCastNothing
{
    public void Example(int? vbInitValue)
    {
        var withDefault = vbInitValue != null ? 7 : default(int?);
        var withNull = vbInitValue != null ? (int?)8 : null;
    }
}",
            @"Public Class WhyWeNeedToCastNothing
    Public Sub Example(vbInitValue As Integer?)
        Dim withDefault = If(vbInitValue IsNot Nothing, 7, DirectCast(Nothing, Integer?))
        Dim withNull = If(vbInitValue IsNot Nothing, CType(8, Integer?), Nothing)
    End Sub
End Class");
    }

    [Fact]
    public async Task Issue486_MustCastForOverloadAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

public partial class WhyWeNeedToCastNothing
{
    public static void CorrectOverloadChosen()
    {
        Console.WriteLine(4011.ToString() + Identity((int?)default));
        Console.WriteLine(4011.ToString() + Identity((int?)null));
        Console.WriteLine(""null"" + Identity(default(string)));
        Console.WriteLine(""null"" + Identity((string)null));
    }

    public static int? Identity(int? vbInitValue)
    {
        return !vbInitValue.HasValue ? 4011 : vbInitValue;
    }

    public static string Identity(string vbInitValue)
    {
        return vbInitValue == null ? ""null"" : vbInitValue;
    }
}",
            @"Imports System

Public Partial Class WhyWeNeedToCastNothing
    Public Shared Sub CorrectOverloadChosen()
        Console.WriteLine(4011.ToString() & Identity(CType(Nothing, Integer?)).ToString())
        Console.WriteLine(4011.ToString() & Identity(CType(Nothing, Integer?)).ToString())
        Console.WriteLine(""null"" & Identity(DirectCast(Nothing, String)))
        Console.WriteLine(""null"" & Identity(CStr(Nothing)))
    End Sub

    Public Shared Function Identity(vbInitValue As Integer?) As Integer?
        Return If(Not vbInitValue.HasValue, 4011, vbInitValue)
    End Function

    Public Shared Function Identity(vbInitValue As String) As String
        Return If(Equals(vbInitValue, Nothing), ""null"", vbInitValue)
    End Function
End Class");
    }

    [Fact]
    public async Task ErroneousCastNothingAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
using System.Linq;

public class Class1 {
    public void Example(DateTime?[] values) {
        DateTime? nullableDate = values.SingleOrDefault(x => x != null);
    }
}",
            @"Imports System.Linq

Public Class Class1
    Public Sub Example(values As Date?())
        Dim nullableDate = values.SingleOrDefault(Function(x) x IsNot Nothing)
    End Sub
End Class", hasLineCommentConversionIssue: true);
    }

    [Fact]
    public async Task EqualsExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class TestClass {
    public TestClass() {
        int i = 0;
        int j = 0;
        string s1 = ""string1"";
        string s2 = ""string2"";
        object object1 = s1;
        object object2 = s2;
        if(i == j)
            DoSomething();
        if(i == s2)
            DoSomething();
        if(i == object1)
            DoSomething();
        if(s1 == j)
            DoSomething();
        if(s1 == s2)
            DoSomething();
        if(s1 == object2)
            DoSomething();
        if(object1 == j)
            DoSomething();
        if(object1 == s2)
            DoSomething();
        if(object1 == object2)
            DoSomething();
    }
    public void DoSomething() { }
}",
            @"Public Class TestClass
    Public Sub New()
        Dim i = 0
        Dim j = 0
        Dim s1 = ""string1""
        Dim s2 = ""string2""
        Dim object1 As Object = s1
        Dim object2 As Object = s2
        If i = j Then DoSomething()
        If i = s2 Then DoSomething()
        If i = object1 Then DoSomething()
        If s1 = j Then DoSomething()
        If Equals(s1, s2) Then DoSomething()
        If s1 Is object2 Then DoSomething()
        If object1 = j Then DoSomething()
        If object1 Is s2 Then DoSomething()
        If object1 Is object2 Then DoSomething()
    End Sub
    Public Sub DoSomething()
    End Sub
End Class

4 source compilation errors:
CS0019: Operator '==' cannot be applied to operands of type 'int' and 'string'
CS0019: Operator '==' cannot be applied to operands of type 'int' and 'object'
CS0019: Operator '==' cannot be applied to operands of type 'string' and 'int'
CS0019: Operator '==' cannot be applied to operands of type 'object' and 'int'");
    }

    [Fact]
    public async Task TaskCompletionExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
using System.Threading.Tasks;
using System.Collections.Concurrent;
public class TestClass {
    private ConcurrentDictionary<Guid,
        TaskCompletionSource<bool>> pendingOrders;
    TaskCompletionSource<bool> orderComplete;
    private void Sdk_OnOrderCompleted(object sender, OrderOutcome e)
    {
        this.pendingOrders.TryRemove(e.OrderId, out var tcs);
        tcs.SetResult(e.Success);
    }
}

public class OrderOutcome
{
    public Guid OrderId { get; set; }
    public bool Success { get; set; }

    public OrderOutcome(Guid orderId, bool success)
    {
        this.OrderId = orderId;
        this.Success = success;
    }
}
"
            , @"Imports System
Imports System.Threading.Tasks
Imports System.Collections.Concurrent

Public Class TestClass
    Private pendingOrders As ConcurrentDictionary(Of Guid, TaskCompletionSource(Of Boolean))
    Private orderComplete As TaskCompletionSource(Of Boolean)
    Private Sub Sdk_OnOrderCompleted(sender As Object, e As OrderOutcome)
        Dim tcs As TaskCompletionSource(Of Boolean) = Nothing
        pendingOrders.TryRemove(e.OrderId, tcs)
        tcs.SetResult(e.Success)
    End Sub
End Class

Public Class OrderOutcome
    Public Property OrderId As Guid
    Public Property Success As Boolean

    Public Sub New(orderId As Guid, success As Boolean)
        Me.OrderId = orderId
        Me.Success = success
    End Sub
End Class
",hasLineCommentConversionIssue:true);
    }

    [Fact]
    public async Task NullableValueComparedToWrappedNullLiteralAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Checks {
    public static bool IsNull(int? n) { return n == null!; }
    public static bool HasValue(int? n) { return n != (null); }
}", @"Public Class Checks
    Public Shared Function IsNull(n As Integer?) As Boolean
        Return n Is Nothing
    End Function
    Public Shared Function HasValue(n As Integer?) As Boolean
        Return n IsNot Nothing
    End Function
End Class");
    }

    [Fact]
    public async Task NullForgivingOperatorAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

public class Node {
    public string? Name { get; set; }
    public Node? Next { get; set; }

    public string Describe(string? prefix, string?[]? parts, Func<string?>? suffix) {
        string text = null!;
        text = prefix!;
        var length = prefix!.Length + parts![0]!.Length;
        var viaConditionalAccess = Next?.Next!.Name;
        Name = default!;
        return text + Next!.Next!.Name! + suffix!()! + length + viaConditionalAccess;
    }
}", @"Imports System

Public Class Node
    Public Property Name As String
    Public Property [Next] As Node

    Public Function Describe(prefix As String, parts As String(), suffix As Func(Of String)) As String
        Dim text As String = Nothing
        text = prefix
        Dim length = prefix.Length + parts(0).Length
        Dim viaConditionalAccess = [Next]?.Next.Name
        Name = Nothing
        Return text & [Next].Next.Name & suffix() & length.ToString() & viaConditionalAccess
    End Function
End Class");
    }

    [Fact]
    public async Task NameOfTypeBesideMemberOfSameNameIgnoringCaseAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;

class TestClass
{
    int console;
    Action action;
    string s = nameof(Console.Out);
}", @"Imports System

Friend Class TestClass
    Private console As Integer
    Private action As Action
    Private s As String = NameOf(System.Console.Out)
End Class");
    }
}