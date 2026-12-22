using System.Threading.Tasks;
using ICSharpCode.CodeConverter.Tests.TestRunners;
using Xunit;

namespace ICSharpCode.CodeConverter.Tests.VB;

public class SpecialConversionTests : ConverterTestBase
{
    [Fact]
    public async Task UncheckedConstantAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"internal partial class TestClass
{
    private const int GENERIC_READ = unchecked((int)0x80000000);
}", @"Friend Partial Class TestClass
    Private Const GENERIC_READ As Integer = &H80000000UI
End Class

1 target compilation errors:
BC30439: Constant expression not representable in type 'Integer'.");
    }

    [Fact]
    public async Task CheckedAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

internal partial class TestClass
{
    private int GENERIC_READ = checked((int) Math.Pow(46341, 2));
}", @"Imports System

Friend Partial Class TestClass
    Private GENERIC_READ As Integer = Math.Truncate(Math.Pow(46341, 2))
End Class
WARNING: Expression at character 85 contained the checked keyword before conversion");
    }

    [Fact]
    public async Task TestSimpleInlineAssignAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    void TestMethod() {
        int a, b;
        b = a = 5;
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        Dim a, b As Integer
        b = CSharpImpl.__Assign(a, 5)
    End Sub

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
    public async Task DerivedClass_AssignAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public abstract class BaseClass {
    public int Property1 { get; set; }
    public BaseClass() { }
}
public class DerivedClass : BaseClass {
    public int Property2 { get; set; }
    public void TestMethod2() {
        Property2 = Property1 = 10;
    }
}",
            @"Public MustInherit Class BaseClass
    Public Property Property1 As Integer
    Public Sub New()
    End Sub
End Class

Public Class DerivedClass
    Inherits BaseClass
    Public Property Property2 As Integer
    Public Sub TestMethod2()
        Property2 = CSharpImpl.__Assign(Property1, 10)
    End Sub

    Private Class CSharpImpl
        <System.Obsolete(""Please refactor calling code to use normal Visual Basic assignment"")>
        Shared Function __Assign(Of T)(ByRef target As T, value As T) As T
            target = value
            Return value
        End Function
    End Class
End Class", conversionOptions: EmptyNamespaceOptionStrictOff);
    }
    [Fact]
    public async Task DoNotGenerateAssignInSeveralClasses_ObsoleteShouldAlsoBeFullQualifiedAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    void TestMethod() {
        int a, b;
        b = a = 5;
    }
}
class TestClass2 { }",
            @"Friend Class TestClass
    Private Sub TestMethod()
        Dim a, b As Integer
        b = CSharpImpl.__Assign(a, 5)
    End Sub

    Private Class CSharpImpl
        <System.Obsolete(""Please refactor calling code to use normal Visual Basic assignment"")>
        Shared Function __Assign(Of T)(ByRef target As T, value As T) As T
            target = value
            Return value
        End Function
    End Class
End Class

Friend Class TestClass2
End Class", conversionOptions: EmptyNamespaceOptionStrictOff);
    }

    [Fact]
    public async Task TestSimplePostIncrementAssignAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass{
    void TestMethod()
    {
        int a = 5, b;
        b = a++;
    }
}",
            @"Friend Class TestClass
    Private Sub TestMethod()
        Dim b As Integer, a = 5
        b = System.Math.Min(System.Threading.Interlocked.Increment(a), a - 1)
    End Sub
End Class", conversionOptions: EmptyNamespaceOptionStrictOff);
    }

    [Fact]
    public async Task RaiseEventOneLinersAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

class TestClass
{
    event EventHandler MyEvent;

    void TestMethod()
    {
        MyEvent(this, EventArgs.Empty);
        if (MyEvent != null) MyEvent(this, EventArgs.Empty);
        MyEvent.Invoke(this, EventArgs.Empty);
        MyEvent?.Invoke(this, EventArgs.Empty);
    }
}", @"Imports System

Friend Class TestClass
    Private Event MyEvent As EventHandler

    Private Sub TestMethod()
        RaiseEvent MyEvent(Me, EventArgs.Empty)
        RaiseEvent MyEvent(Me, EventArgs.Empty)
        RaiseEvent MyEvent(Me, EventArgs.Empty)
        RaiseEvent MyEvent(Me, EventArgs.Empty)
    End Sub
End Class");
    }

    [Fact]
    public async Task RaiseEventInElseAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

public class Foo
{
    public event EventHandler<EventArgs> Bar;

    protected void OnBar(EventArgs e)
    {
        if (Bar == null)
            System.Diagnostics.Debug.WriteLine(""No subscriber"");
        else
            Bar.Invoke(this, e);
    }
}", @"Imports System

Public Class Foo
    Public Event Bar As EventHandler(Of EventArgs)

    Protected Sub OnBar(e As EventArgs)
        If BarEvent Is Nothing Then
            Debug.WriteLine(""No subscriber"")
        Else
            RaiseEvent Bar(Me, e)
        End If
    End Sub
End Class
");
    }

    [Fact]
    public async Task RaiseEventReversedConditionalAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

class TestClass
{
    event EventHandler MyEvent;

    void TestMethod()
    {
        if (null != MyEvent) { MyEvent(this, EventArgs.Empty); }
    }
}", @"Imports System

Friend Class TestClass
    Private Event MyEvent As EventHandler

    Private Sub TestMethod()
        RaiseEvent MyEvent(Me, EventArgs.Empty)
    End Sub
End Class");
    }

    [Fact]
    public async Task RaiseEventQualifiedAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

class TestClass
{
    event EventHandler MyEvent;

    void TestMethod()
    {
        if (this.MyEvent != null) this.MyEvent(this, EventArgs.Empty);
    }
}", @"Imports System

Friend Class TestClass
    Private Event MyEvent As EventHandler

    Private Sub TestMethod()
        RaiseEvent MyEvent(Me, EventArgs.Empty)
    End Sub
End Class");
    }

    [Fact]
    public async Task RaiseEventInNestedBracketsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

class TestClass
{
    event EventHandler MyEvent;

    void TestMethod()
    {
        if ((MyEvent != null)) this.MyEvent.Invoke(this, EventArgs.Empty);
    }
}", @"Imports System

Friend Class TestClass
    Private Event MyEvent As EventHandler

    Private Sub TestMethod()
        RaiseEvent MyEvent(Me, EventArgs.Empty)
    End Sub
End Class");
    }

    [Fact]
    public async Task RaiseEventQualifiedWithNestedBracketsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

class TestClass
{
    event EventHandler MyEvent;

    void TestMethod()
    {
        if ((this.MyEvent != null)) { this.MyEvent(this, EventArgs.Empty); }
    }
}", @"Imports System

Friend Class TestClass
    Private Event MyEvent As EventHandler

    Private Sub TestMethod()
        RaiseEvent MyEvent(Me, EventArgs.Empty)
    End Sub
End Class");
    }

    /// <summary>
    /// Intentionally unknown type used to ensure imperfect compilation errs towards common case
    /// </summary>
    [Fact]
    public async Task IfStatementSimilarToRaiseEventAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    void TestMethod()
    {
        if (FullImage != null) DrawImage();
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        If FullImage IsNot Nothing Then DrawImage()
    End Sub
End Class

2 source compilation errors:
CS0103: The name 'FullImage' does not exist in the current context
CS0103: The name 'DrawImage' does not exist in the current context
2 target compilation errors:
BC30451: 'FullImage' is not declared. It may be inaccessible due to its protection level.
BC30451: 'DrawImage' is not declared. It may be inaccessible due to its protection level.", expectCompilationErrors: true);
    }

    /// <summary>
    /// Intentionally unknown type used to ensure imperfect compilation errs towards common case
    /// </summary>
    [Fact]
    public async Task IfStatementSimilarToRaiseEventRegressionTestAsync()
    {
        // regression test:
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    void TestMethod()
    {
        if (FullImage != null) e.DrawImage();
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        If FullImage IsNot Nothing Then e.DrawImage()
    End Sub
End Class

2 source compilation errors:
CS0103: The name 'FullImage' does not exist in the current context
CS0103: The name 'e' does not exist in the current context
2 target compilation errors:
BC30451: 'FullImage' is not declared. It may be inaccessible due to its protection level.
BC30451: 'e' is not declared. It may be inaccessible due to its protection level.", expectCompilationErrors: true);
    }

    /// <summary>
    /// Intentionally unknown type used to ensure imperfect compilation errs towards common case
    /// </summary>
    [Fact]
    public async Task IfStatementSimilarToRaiseEventWithBracesAnotherAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    void TestMethod()
    {
        if (FullImage != null) { DrawImage(); }
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        If FullImage IsNot Nothing Then
            DrawImage()
        End If
    End Sub
End Class

2 source compilation errors:
CS0103: The name 'FullImage' does not exist in the current context
CS0103: The name 'DrawImage' does not exist in the current context
2 target compilation errors:
BC30451: 'FullImage' is not declared. It may be inaccessible due to its protection level.
BC30451: 'DrawImage' is not declared. It may be inaccessible due to its protection level.", expectCompilationErrors: true);
    }

    /// <summary>
    /// Intentionally unknown type used to ensure imperfect compilation errs towards common case
    /// </summary>
    [Fact]
    public async Task IfStatementSimilarToRaiseEventAnother2Async()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    void TestMethod()
    {
        if (Tiles != null) foreach (Tile t in Tiles) this.TileTray.Controls.Remove(t);
    }
}", @"Friend Class TestClass
    Private Sub TestMethod()
        If Tiles IsNot Nothing Then
            For Each t As Tile In Tiles
                Me.TileTray.Controls.Remove(t)
            Next
        End If
    End Sub
End Class

3 source compilation errors:
CS0103: The name 'Tiles' does not exist in the current context
CS0246: The type or namespace name 'Tile' could not be found (are you missing a using directive or an assembly reference?)
CS1061: 'TestClass' does not contain a definition for 'TileTray' and no accessible extension method 'TileTray' accepting a first argument of type 'TestClass' could be found (are you missing a using directive or an assembly reference?)
3 target compilation errors:
BC30451: 'Tiles' is not declared. It may be inaccessible due to its protection level.
BC30002: Type 'Tile' is not defined.
BC30456: 'TileTray' is not a member of 'TestClass'.", expectCompilationErrors: true);
    }

    /// <summary>
    /// VB's overload resolution is much poorer than C#'s in relation to Func/Action (in C# it was improved to support Linq method chaining, but VB has a more extensive query syntax instead)
    /// If there are any overloads (including the extension method version of a method vs its non extension method version), VB needs an exact match (with no narrowing conversions).
    /// This means Funcs/Actions need to be wrapped in a typed constructor such as New Action(Of String)
    /// </summary>
    [Fact]
    public async Task AddressOfWhereVbTypeInferenceIsWeakerAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;

static class TestClass
{
    private static object TypeSwitch(this object obj, Func<string, object> matchFunc1, Func<int, object> matchFunc2, Func<object, object> defaultFunc)
    {
        return null;
    }

    private static object ConvertInt(int node)
    {
        return node;
    }

    private static object ConvertString(string node)
    {
        return node;
    }

    public static object Convert(object node)
    {
        return node.TypeSwitch(ConvertString, ConvertInt, _ => throw new NotImplementedException($""Conversion for '{node.GetType()}' not implemented""));
    }
}", @"Imports System
Imports System.Runtime.CompilerServices

Friend Module TestClass
    <Extension()>
    Private Function TypeSwitch(obj As Object, matchFunc1 As Func(Of String, Object), matchFunc2 As Func(Of Integer, Object), defaultFunc As Func(Of Object, Object)) As Object
        Return Nothing
    End Function

    Private Function ConvertInt(node As Integer) As Object
        Return node
    End Function

    Private Function ConvertString(node As String) As Object
        Return node
    End Function

    Public Function Convert(node As Object) As Object
        Return node.TypeSwitch(New Func(Of String, Object)(AddressOf ConvertString), New Func(Of Integer, Object)(AddressOf ConvertInt), Function(__)
                                                                                                                                             Throw New NotImplementedException($""Conversion for '{node.GetType()}' not implemented"")
                                                                                                                                         End Function)
    End Function
End Module");
    }

    [Fact]
    public async Task HexAndBinaryLiteralsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class Test
{
    public int CR = 0x0D * 0b1;
}", @"Friend Class Test
    Public CR As Integer = &H0D * &B1
End Class");
    }

    [Fact]
    public async Task Issue695HexAndBinaryLiteralsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class Test
{
    public decimal Int32Start   = 0x0;
    public decimal Int32End     = 0x7FFFFFFF;
    public decimal UInt32Start  = 0x80000000;
    public decimal UInt32End    = 0xFFFFFFFF;
    public decimal Int64Start   = 0x100000000;
    public decimal Int64End     = 0x7FFFFFFFFFFFFFFF;
    public decimal UInt64Start  = 0x8000000000000000;
    public decimal UInt64End    = 0xFFFFFFFFFFFFFFFF;
}", @"Friend Class Test
    Public Int32Start As Decimal = &H0
    Public Int32End As Decimal = &H7FFFFFFF
    Public UInt32Start As Decimal = &H80000000UI
    Public UInt32End As Decimal = &HFFFFFFFFUI
    Public Int64Start As Decimal = &H100000000
    Public Int64End As Decimal = &H7FFFFFFFFFFFFFFF
    Public UInt64Start As Decimal = &H8000000000000000UL
    Public UInt64End As Decimal = &HFFFFFFFFFFFFFFFFUL
End Class");
    }

    [Fact]
    public async Task CaseConflict_LocalWithLocalAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"void Test() {
    object aB = 5;
    int Ab = (int) o;
}",
            @"Private Sub Test()
    Dim aB As Object = 5
    Dim lAb = CInt(o)
End Sub

1 source compilation errors:
CS0103: The name 'o' does not exist in the current context
1 target compilation errors:
BC30451: 'o' is not declared. It may be inaccessible due to its protection level.");
    }
    [Fact]
    public async Task CaseConflict_LocalWithLocalInMethodAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"void Test() {
    object test = 5;
    int tesT = (int) o;
}",
            @"Private Sub Test()
    Dim lTest As Object = 5
    Dim lTesT1 = CInt(o)
End Sub

1 source compilation errors:
CS0103: The name 'o' does not exist in the current context
1 target compilation errors:
BC30451: 'o' is not declared. It may be inaccessible due to its protection level.");
    }
    [Fact]
    public async Task CaseConflict_LocalWithLocalInPropertyAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public int Test {
    get {
        object test = 5;
        int tesT = (int) o;
        return test;
    }
}",
            @"Public ReadOnly Property Test As Integer
    Get
        Dim lTest As Object = 5
        Dim lTesT1 = CInt(o)
        Return lTest
    End Get
End Property

2 source compilation errors:
CS0103: The name 'o' does not exist in the current context
CS0266: Cannot implicitly convert type 'object' to 'int'. An explicit conversion exists (are you missing a cast?)
1 target compilation errors:
BC30451: 'o' is not declared. It may be inaccessible due to its protection level.");
    }

    [Fact]
    public async Task CaseConflict_LocalWithLocalInEventAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    System.EventHandler test;

    public event System.EventHandler Test {
        add {
            object teSt = 5;
            int tesT = (int)o;
            test += value;
        }
        remove {
            object teSt = 5;
            int tesT = (int)o;
            test -= value;
        }
    }
}",
            @"Friend Class TestClass
    Private testField As EventHandler

    Public Custom Event Test As EventHandler
        AddHandler(value As EventHandler)
            Dim lTeSt As Object = 5
            Dim lTesT1 = CInt(o)
            testField = [Delegate].Combine(testField, value)
        End AddHandler
        RemoveHandler(value As EventHandler)
            Dim lTeSt As Object = 5
            Dim lTesT1 = CInt(o)
            testField = [Delegate].Remove(testField, value)
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
            testField?(sender, e)
        End RaiseEvent
    End Event
End Class

1 source compilation errors:
CS0103: The name 'o' does not exist in the current context
1 target compilation errors:
BC30451: 'o' is not declared. It may be inaccessible due to its protection level.");
    }
    [Fact]
    public async Task CaseConflict_LocalWithArgumentMethodAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"int Method(object test) {
    int tesT = (int)test;
    return tesT;
}",
            @"Private Function Method(test As Object) As Integer
    Dim lTesT As Integer = test
    Return lTesT
End Function");
    }
    [Fact]
    public async Task CaseConflict_VariableOfStatementWithoutBlockAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    int Total(int I, string[] Names, System.IDisposable Resource) {
        int sum = 0;
        for (int i = 0; i < 3; i++) sum += i;
        foreach (var names in Names) sum += names.Length;
        foreach (var total in Names)
            if (total != null) sum += total.Length;
        using (var resource = Resource) sum++;
        switch (sum) {
            case 1:
                int SUM = 2;
                return SUM;
        }
        return sum + I;
    }
}",
            @"Friend Class TestClass
    Private Function Total(I As Integer, Names As String(), Resource As IDisposable) As Integer
        Dim sum = 0
        For lI = 0 To 2
            sum += lI
        Next
        For Each lNames In Names
            sum += lNames.Length
        Next
        For Each lTotal In Names
            If Not Equals(lTotal, Nothing) Then sum += lTotal.Length
        Next
        Using lResource = Resource
            sum += 1
        End Using
        Select Case sum
            Case 1
                Dim lSUM = 2
                Return lSUM
        End Select
        Return sum + I
    End Function
End Class");
    }

    [Fact]
    public async Task CaseConflict_VariableDeclaredInAnExpressionAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
using System.Linq;

class TestClass {
    static bool TryGet(out string result) { result = null; return false; }

    int InStatementsWithoutBlocks(object o, bool a, string s, string t, string u, string v) {
        int sum = 0;
        while (TryGet(out var S)) sum += S.Length;
        if (a) if (o is string T) sum += T.Length;
        if (a) sum++; else TryGet(out var U);
        do sum++; while (TryGet(out var V));
        return sum + s.Length + t.Length + u.Length + v.Length;
    }

    string Named(object o) { if (o is string named) return named; return null; }

    int InLambdas(string s, string t) {
        Func<string, int> parameter = T => T.Length;
        return parameter(t) + s.Length;
    }

    int InCatchFilter(int e, int ex) {
        try { return e; } catch (Exception E) when (E is ArgumentException EX) { return EX.Message.Length + ex; }
    }

    int InQuery(int[] xs, int x, int y) {
        var q = from X in xs let Y = X + 1 select X + Y;
        return q.Sum() + x + y;
    }
}",
            @"Imports System
Imports System.Linq
Imports System.Runtime.InteropServices

Friend Class TestClass
    Private Shared Function TryGet(<Out> ByRef result As String) As Boolean
        result = Nothing
        Return False
    End Function

    Private Function InStatementsWithoutBlocks(o As Object, a As Boolean, s As String, t As String, u As String, v As String) As Integer
        Dim sum = 0
        Dim lS As String = Nothing

        While TryGet(lS)
            sum += lS.Length
        End While
        Dim lT As String = Nothing

        If a Then
            If CSharpImpl.__Assign(lT, TryCast(o, String)) IsNot Nothing Then sum += lT.Length
        End If
        Dim lU As String = Nothing

        If a Then
            sum += 1
        Else
            TryGet(lU)
        End If
        Dim lV As String = Nothing

        Do
            sum += 1
        Loop While TryGet(lV)
        Return sum + s.Length + t.Length + u.Length + v.Length
    End Function

    Private Function Named(o As Object) As String
        Dim lNamed As String = Nothing
        If CSharpImpl.__Assign(lNamed, TryCast(o, String)) IsNot Nothing Then Return lNamed
        Return Nothing
    End Function

    Private Function InLambdas(s As String, t As String) As Integer
        Dim parameter As Func(Of String, Integer) = Function(pT) pT.Length
        Return parameter(t) + s.Length
    End Function

    Private Function InCatchFilter(e As Integer, ex As Integer) As Integer
        Dim lEX As ArgumentException = Nothing

        Try
            Return e
        Catch lE As Exception When CSharpImpl.__Assign(lEX, TryCast(lE, ArgumentException)) IsNot Nothing
            Return lEX.Message.Length + ex
        End Try
    End Function

    Private Function InQuery(xs As Integer(), x As Integer, y As Integer) As Integer
        Dim q = From rX In xs Let rY = rX + 1 Select rX + rY
        Return q.Sum() + x + y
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
    public async Task CaseConflict_NamesDecidedOncePerMemberAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

class TestClass {
    int NewNameAlreadyInUse(int I, int x) {
        int lI = 100, sum = 0;
        for (int i = 0; i < 3; i++) sum += i;
        if (sum > 0) { int Foo = 1; int foo = 2; int lFoo = 3; sum += Foo + foo + lFoo; }
        Func<int, int> twice = X => { int pX = 2; return X * pX + x; };
        return twice(sum) + lI + I;
    }

    int SiblingScopesAroundLocal(int[] first, int[] second) {
        int sum = 0;
        foreach (var item in first) { sum += item; }
        int Item = 5;
        foreach (var item in second) { sum += item + Item; }
        { int abc = 1; sum += abc; }
        int Abc = 5;
        { int ABC = 2; sum += ABC + Abc; }
        return sum;
    }

    int Total(object o) {
        if (o is string total) return total.Length;
        while (int.TryParse(o.ToString(), out var TOTAL)) return TOTAL;
        return 0;
    }

    int Setter { set { int Value = value; Console.Write(Value); } }
}",
            @"Imports System

Friend Class TestClass
    Private Function NewNameAlreadyInUse(I As Integer, x As Integer) As Integer
        Dim lI = 100, sum = 0
        For lI1 = 0 To 2
            sum += lI1
        Next
        If sum > 0 Then
            Dim Foo = 1
            Dim lFoo1 = 2
            Dim lFoo = 3
            sum += Foo + lFoo1 + lFoo
        End If
        Dim twice As Func(Of Integer, Integer) = Function(pX1)
                                                     Dim pX = 2
                                                     Return pX1 * pX + x
                                                 End Function
        Return twice(sum) + lI + I
    End Function

    Private Function SiblingScopesAroundLocal(first As Integer(), second As Integer()) As Integer
        Dim sum = 0
        For Each item In first
            sum += item
        Next
        Dim lItem = 5
        For Each item In second
            sum += item + lItem
        Next
        If True Then
            Dim abc = 1
            sum += abc
        End If
        Dim lAbc = 5
        If True Then
            Dim ABC = 2
            sum += ABC + lAbc
        End If
        Return sum
    End Function

    Private Function Total(o As Object) As Integer
        Dim lTotal As String = Nothing
        If CSharpImpl.__Assign(lTotal, TryCast(o, String)) IsNot Nothing Then Return lTotal.Length
        Dim lTOTAL1 As Integer = Nothing

        While Integer.TryParse(o.ToString(), lTOTAL1)
            Return lTOTAL1
        End While
        Return 0
    End Function

    Private WriteOnly Property Setter As Integer
        Set(value As Integer)
            Dim lValue = value
            Console.Write(lValue)
        End Set
    End Property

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
    public async Task NonConflictingArgument_PropertyAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class TestClass {
    public int Value {
        get { return GetValue(); }
        set { SetValue(value) }
    }
    int GetValue() { return 0; }
    void SetValue(int value) { }
}",
            @"Public Class TestClass
    Public Property Value As Integer
        Get
            Return GetValue()
        End Get
        Set(value As Integer)
            SetValue(value)
        End Set
    End Property
    Private Function GetValue() As Integer
        Return 0
    End Function
    Private Sub SetValue(value As Integer)
    End Sub
End Class

1 source compilation errors:
CS1002: ; expected");
    }
    [Fact]
    public async Task NonConflictingArgument_EventAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

public class TestClass {
    EventHandler value;
    public event EventHandler Value {
        add { this.value += value; }
        remove { this.value -= value; }
    }
}",
            @"Imports System

Public Class TestClass
    Private valueField As EventHandler
    Public Custom Event Value As EventHandler
        AddHandler(value As EventHandler)
            valueField = [Delegate].Combine(valueField, value)
        End AddHandler
        RemoveHandler(value As EventHandler)
            valueField = [Delegate].Remove(valueField, value)
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
            valueField?(sender, e)
        End RaiseEvent
    End Event
End Class");
    }
    [Fact]
    public async Task CaseConflict_FieldAndInterfacePropertyAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public interface IInterface {
    int Prop { get; set; }
}
public class TestClass : IInterface {
    int prop;
    int IInterface.Prop {
        get { return prop; }
        set { prop = value;}
    }
}",
            @"Public Interface IInterface
    Property Prop As Integer
End Interface

Public Class TestClass
    Implements IInterface
    Private propField As Integer
    Private Property Prop As Integer Implements IInterface.Prop
        Get
            Return propField
        End Get
        Set(value As Integer)
            propField = value
        End Set
    End Property
End Class");
    }
    [Fact]
    public async Task CaseConflict_ForeignNamespaceAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"namespace System {
    public class TestClass {
        int test;
        public int Test { get { return test; } }
    }
}",
            @"Namespace System
    Public Class TestClass
        Private testField As Integer
        Public ReadOnly Property Test As Integer
            Get
                Return testField
            End Get
        End Property
    End Class
End Namespace");
    }

    [Fact]
    public async Task ConstantsShouldBeQualifiedAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class TestClass {
    public void Method() {
        string vbLf = ""\n"";
        string vbCrLf = ""\r\n"";
    }
}",
            @"Public Class TestClass
    Public Sub Method()
        Dim vbLf = Microsoft.VisualBasic.vbLf
        Dim vbCrLf = Microsoft.VisualBasic.vbCrLf
    End Sub
End Class", conversionOptions: EmptyNamespaceOptionStrictOff);
    }

    [Fact]
    public async Task ExplicitImplementationsMustNotDifferOnlyByReturnTypeAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Collections;
using System.Collections.Generic;

public class AdditionalLocals : IEnumerable<KeyValuePair<string, int>>
{
    private readonly Stack<Dictionary<string, int>> _additionalLocals = new Stack<Dictionary<string, int>>();

    public IEnumerator<KeyValuePair<string, int>> GetEnumerator()
    {
        return _additionalLocals.Peek().GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return _additionalLocals.Peek().GetEnumerator();
    }
}",
            @"Imports System.Collections
Imports System.Collections.Generic

Public Class AdditionalLocals
    Implements IEnumerable(Of KeyValuePair(Of String, Integer))
    Private ReadOnly _additionalLocals As Stack(Of Dictionary(Of String, Integer)) = New Stack(Of Dictionary(Of String, Integer))()

    Public Function GetEnumerator() As IEnumerator(Of KeyValuePair(Of String, Integer)) Implements IEnumerable(Of KeyValuePair(Of String, Integer)).GetEnumerator
        Return _additionalLocals.Peek().GetEnumerator()
    End Function

    Private Function GetEnumerator1() As IEnumerator Implements IEnumerable.GetEnumerator
        Return _additionalLocals.Peek().GetEnumerator()
    End Function
End Class", conversionOptions: EmptyNamespaceOptionStrictOff);
    }
}