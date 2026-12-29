using System.Threading.Tasks;
using ICSharpCode.CodeConverter.VB;
using ICSharpCode.CodeConverter.Tests.TestRunners;
using Xunit;

namespace ICSharpCode.CodeConverter.Tests.VB;

public class TypeCastTests : ConverterTestBase
{
    [Fact]
    public async Task CastObjectToIntegerAsync()
    {
        // The leading and trailing newlines check that surrounding trivia is selected as part of this (in the comments auto-testing)
        await TestConversionCSharpToVisualBasicAsync(
            @"
void Test()
{
    object o = 5;
    int i = (int) o;
}
", @"
Private Sub Test()
    Dim o As Object = 5
    Dim i As Integer = o
End Sub
");
    }

    [Fact]
    public async Task CastObjectToStringAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"void Test()
{
    object o = ""Test"";
    string s = (string) o;
}", @"Private Sub Test()
    Dim o As Object = ""Test""
    Dim s = CStr(o)
End Sub");
    }

    [Fact]
    public async Task CastObjectToGenericListAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"void Test()
{
    object o = new System.Collections.Generic.List<int>();
    System.Collections.Generic.List<int> l = (System.Collections.Generic.List<int>) o;
}", @"Private Sub Test()
    Dim o As Object = New List(Of Integer)()
    Dim l = CType(o, List(Of Integer))
End Sub");
    }

    [Fact]
    public async Task TryCastObjectToIntegerAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"void Test()
{
    object o = 5;
    System.Nullable<int> i = o as int?;
}", @"Private Sub Test()
    Dim o As Object = 5
    Dim i As Integer? = o
End Sub");
    }

    [Fact]
    public async Task TryCastObjectToGenericListAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"void Test()
{
    object o = new System.Collections.Generic.List<int>();
    System.Collections.Generic.List<int> l = o as System.Collections.Generic.List<int>;
}", @"Private Sub Test()
    Dim o As Object = New List(Of Integer)()
    Dim l As List(Of Integer) = TryCast(o, List(Of Integer))
End Sub");
    }

    [Fact]
    public async Task TryCastObjectToGenericTypeAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"T Test<T>() where T : class {
    return this as T;
}
",
            @"Private Function Test(Of T As Class)() As T
    Return TryCast(Me, T)
End Function
");
    }

    [Fact]
    public async Task CastConstantNumberToLongAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"void Test()
{
    object o = 5L;
}", @"Private Sub Test()
    Dim o As Object = 5L
End Sub");
    }

    [Fact]
    public async Task CastConstantNumberToFloatAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"void Test()
{
    object o = 5.0f;
}", @"Private Sub Test()
    Dim o As Object = 5.0F
End Sub");
    }

    [Fact]
    public async Task CastConstantNumberToDecimalAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"void Test()
{
    object o = 5.0m;
}", @"Private Sub Test()
    Dim o As Object = 5.0D
End Sub");
    }

    [Fact]
    public async Task CastConstantNumberToCharacterAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"void Test() {
    char CR = (char)0xD;
}",
            @"Private Sub Test()
    Dim CR = Microsoft.VisualBasic.ChrW(&HD)
End Sub", conversionOptions: EmptyNamespaceOptionStrictOff);
    }
    [Fact]
    public async Task CastCharacterToNumberAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"void Test() {
    byte a = (byte)'A';
    decimal b = (byte)'B';
}",
            @"Private Sub Test()
    Dim a As Byte = Microsoft.VisualBasic.AscW(""A""c)
    Dim b As Decimal = Microsoft.VisualBasic.AscW(""B""c)
End Sub", conversionOptions: EmptyNamespaceOptionStrictOff);
    }
    [Fact(Skip = "Many code generation")]
    public async Task CastCharacterIncrementAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"void Test() {
    char a = 'A';
    a++;
}
",
            @"Private Sub Test()
    Dim a As Char = ""A""c
    a == ChrW(AscW(a) + 1)
End Sub");
    }
    [Fact]
    public async Task MethodInvocationAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Test {
    public void TestMethod() { }
}
public class Test2 {
    public void TestMethod(object o) {
        ((Test)o).TestMethod();
    }
}",
            @"Public Class Test
    Public Sub TestMethod()
    End Sub
End Class

Public Class Test2
    Public Sub TestMethod(o As Object)
        CType(o, Test).TestMethod()
    End Sub
End Class");
    }

    [Fact]
    public async Task MethodInvocation_TryCastAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Test {
    public void TestMethod() { }
}
public class Test2 {
    public void TestMethod(object o) {
        (o as Test).TestMethod();
    }
}",
            @"Public Class Test
    Public Sub TestMethod()
    End Sub
End Class

Public Class Test2
    Public Sub TestMethod(o As Object)
        TryCast(o, Test).TestMethod()
    End Sub
End Class");
    }

    [Fact]
    public async Task CastFractionalToInteger_TruncatesTowardsZeroAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

public partial class A
{
    public static void Main()
    {
        double foo = 0.6d;
        int bar = (int)foo;
        int baz = (int)Math.Ceiling(foo);
        Console.WriteLine(bar);
        Console.WriteLine(baz);
    }
}",
            @"Imports System

Public Partial Class A
    Public Shared Sub Main()
        Dim foo = 0.6R
        Dim bar As Integer = Math.Truncate(foo)
        Dim baz As Integer = Math.Truncate(Math.Ceiling(foo))
        Console.WriteLine(bar)
        Console.WriteLine(baz)
    End Sub
End Class");
    }

    [Fact]
    public async Task CastFractionalToInteger_TruncatedConstantAndBoxedValueAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class A
{
    const int TruncatedConstant = (int)0.6;
    void Test(double d, decimal m)
    {
        object boxed = (int)d;
        long fromDecimal = (long)m;
        object boxedConstant = (long)2.5;
    }
}",
            @"Public Class A
    Const TruncatedConstant As Integer = 0
    Private Sub Test(d As Double, m As Decimal)
        Dim boxed As Object = CInt(Math.Truncate(d))
        Dim fromDecimal As Long = Math.Truncate(m)
        Dim boxedConstant As Object = CLng(2)
    End Sub
End Class");
    }

    [Fact]
    public async Task NativeIntegerTypesAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Test {
    private nint _signed;
    private nuint _unsigned;
    public nuint TestMethod(nint value, int i, uint u) {
        _signed = value;
        _signed = (nint)i;
        _unsigned = (nuint)u;
        return _unsigned;
    }
}",
            @"Public Class Test
    Private _signed As IntPtr
    Private _unsigned As UIntPtr
    Public Function TestMethod(value As IntPtr, i As Integer, u As UInteger) As UIntPtr
        _signed = value
        _signed = CType(i, IntPtr)
        _unsigned = CType(u, UIntPtr)
        Return _unsigned
    End Function
End Class");
    }

    [Fact]
    public async Task IntPtrArgumentAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
using System.Runtime.InteropServices;

class NativeMethods {
    [DllImport(""user32.dll"", EntryPoint = ""GetWindowLongPtr"")]
    static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);
    public static long GetWindowLong(IntPtr hWnd, int nIndex) {
        return GetWindowLongPtr64(hWnd, nIndex).ToInt64();
    }
}",
            @"Imports System
Imports System.Runtime.InteropServices

Friend Class NativeMethods
    <DllImport(""user32.dll"", EntryPoint:=""GetWindowLongPtr"")>
    Private Shared Function GetWindowLongPtr64(hWnd As IntPtr, nIndex As Integer) As IntPtr
    End Function
    Public Shared Function GetWindowLong(hWnd As IntPtr, nIndex As Integer) As Long
        Return GetWindowLongPtr64(hWnd, nIndex).ToInt64()
    End Function
End Class");
    }

    [Fact]
    public async Task NativeIntegerTypeContextsAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
using System.Collections.Generic;

public class Test {
    public nint[] Array = new nint[1];
    public List<nuint> List = new List<nuint>();
    public nint? Nullable;
    public Func<nint, nuint> Convert;

    public Type TestMethod() {
        nint local = 5;
        var inferred = (nint)local;
        nint max = nint.MaxValue;
        nint zero = default(nint);
        nint none = default;
        Nullable = local;
        return typeof(nuint);
    }
}",
            @"Imports System
Imports System.Collections.Generic

Public Class Test
    Public Array As IntPtr() = New IntPtr(0) {}
    Public List As List(Of UIntPtr) = New List(Of UIntPtr)()
    Public Nullable As IntPtr?
    Public Convert As Func(Of IntPtr, UIntPtr)

    Public Function TestMethod() As Type
        Dim local As IntPtr = 5
        Dim inferred = local
        Dim max = IntPtr.MaxValue
        Dim zero As IntPtr = Nothing
        Dim none As IntPtr = Nothing
        Nullable = local
        Return GetType(UIntPtr)
    End Function
End Class");
    }

    [Fact]
    public async Task UserTypeNamedNintAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

class nint { }

class Test {
    private nint _custom = new nint();
    private IntPtr _pointer = IntPtr.Zero;
    private System.UIntPtr _unsigned = System.UIntPtr.Zero;
}",
            @"Imports System

Friend Class nint
End Class

Friend Class Test
    Private _custom As nint = New nint()
    Private _pointer As IntPtr = IntPtr.Zero
    Private _unsigned As UIntPtr = UIntPtr.Zero
End Class");
    }

    [Fact]
    public async Task NativeIntegerOperatorsAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Test {
    public long TestMethod(nint start, nint end, nuint size, int offset, long total) {
        nint distance = end - start;
        nint next = start + offset;
        bool before = start < end;
        bool same = start == end;
        nint half = distance / 2;
        nuint doubled = size * 2;
        nint negated = -distance;
        distance += end;
        distance -= 1;
        total += start;
        return total + distance;
    }
}",
            @"Public Class Test
    Public Function TestMethod(start As IntPtr, [end] As IntPtr, size As UIntPtr, offset As Integer, total As Long) As Long
        Dim distance = CType(CLng([end]) - CLng(start), IntPtr)
        Dim [next] = start + offset
        Dim before = CLng(start) < CLng([end])
        Dim same = start = [end]
        Dim half = CType(CLng(distance) \ 2, IntPtr)
        Dim doubled = CType(CULng(size) * CULng(2), UIntPtr)
        Dim negated = CType(-CLng(distance), IntPtr)
        distance = CType(CLng(distance) + CLng([end]), IntPtr)
        distance -= 1
        total = total + CLng(start)
        Return total + CLng(distance)
    End Function
End Class");
    }

    [Fact]
    public async Task NullArgumentKeepsOverloadWithReferenceTypeParameterAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Target {
    public Target(int i) { }
    public Target(object o) { }
    public Target(string s, string t) : this(null) { }
    public static string F(int i) { return ""int""; }
    public static string F(object o) { return ""object""; }
    public static string G(int? i, string s) { return ""int?""; }
    public static string G(object o, string s) { return ""object""; }
    public static string H(string s) { return ""string""; }
    public static string H(object o) { return ""object""; }
    public static string Single(string s) { return s; }
    public string this[int i] { get { return ""int""; } }
    public string this[object o] { get { return ""object""; } }
}
public class Derived : Target {
    public Derived() : base(null) { }
}
public class Usage {
    public string Run(Target t) {
        return Target.F(null) + Target.F((null)) + Target.G(null, null) + Target.G(s: null, o: null) + Target.H(null) + Target.Single(null)
            + t[null] + Target.F(default) + Target.F(default(object));
    }
}",
            @"Public Class Target
    Public Sub New(i As Integer)
    End Sub
    Public Sub New(o As Object)
    End Sub
    Public Sub New(s As String, t As String)
        Me.New(DirectCast(Nothing, Object))
    End Sub
    Public Shared Function F(i As Integer) As String
        Return ""int""
    End Function
    Public Shared Function F(o As Object) As String
        Return ""object""
    End Function
    Public Shared Function G(i As Integer?, s As String) As String
        Return ""int?""
    End Function
    Public Shared Function G(o As Object, s As String) As String
        Return ""object""
    End Function
    Public Shared Function H(s As String) As String
        Return ""string""
    End Function
    Public Shared Function H(o As Object) As String
        Return ""object""
    End Function
    Public Shared Function [Single](s As String) As String
        Return s
    End Function
    Default Public ReadOnly Property Item(i As Integer) As String
        Get
            Return ""int""
        End Get
    End Property
    Default Public ReadOnly Property Item(o As Object) As String
        Get
            Return ""object""
        End Get
    End Property
End Class

Public Class Derived
    Inherits Target
    Public Sub New()
        MyBase.New(DirectCast(Nothing, Object))
    End Sub
End Class

Public Class Usage
    Public Function Run(t As Target) As String
        Return Target.F(DirectCast(Nothing, Object)) & Target.F(DirectCast(Nothing, Object)) & Target.G(Nothing, Nothing) & Target.G(s:=Nothing, o:=Nothing) & Target.H(Nothing) & Target.Single(Nothing) & t(DirectCast(Nothing, Object)) & Target.F(Nothing) & Target.F(DirectCast(Nothing, Object))
    End Function
End Class");
    }

    [Fact]
    public async Task NullArgumentOnItsOwnLineKeepsItsCommentAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Target {
    public static string F(int i) { return ""int""; }
    public static string F(object o) { return ""object""; }
    public static string Run() {
        return F(
            null // the object overload
        );
    }
}",
            @"Public Class Target
    Public Shared Function F(i As Integer) As String
        Return ""int""
    End Function
    Public Shared Function F(o As Object) As String
        Return ""object""
    End Function
    Public Shared Function Run() As String
        Return F(DirectCast(Nothing, Object)) ' the object overload
    End Function
End Class");
    }

    [Fact]
    public async Task NullArgumentKeepsParamsOverloadInNormalFormAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Target {
    public static string P(int i) { return ""int""; }
    public static string P(params int[] values) { return ""params""; }
    public static string Q(params int[] values) { return ""params""; }
    public static string Run() { return P(null) + Q(null); }
}",
            @"Public Class Target
    Public Shared Function P(i As Integer) As String
        Return ""int""
    End Function
    Public Shared Function P(ParamArray values As Integer()) As String
        Return ""params""
    End Function
    Public Shared Function Q(ParamArray values As Integer()) As String
        Return ""params""
    End Function
    Public Shared Function Run() As String
        Return P(DirectCast(Nothing, Integer())) & Q(Nothing)
    End Function
End Class");
    }

    [Fact]
    public async Task NullArgumentKeepsExtensionMethodOverloadWithReferenceTypeParameterAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public static class Extensions {
    public static string E(this string s, System.DateTime d) { return ""DateTime""; }
    public static string E(this string s, object o) { return ""object""; }
}
public class Usage {
    public string Run(string s) { return s.E(null); }
}",
            @"Imports System.Runtime.CompilerServices

Public Module Extensions
    <Extension()>
    Public Function E(s As String, d As Date) As String
        Return ""DateTime""
    End Function
    <Extension()>
    Public Function E(s As String, o As Object) As String
        Return ""object""
    End Function
End Module

Public Class Usage
    Public Function Run(s As String) As String
        Return s.E(DirectCast(Nothing, Object))
    End Function
End Class");
    }

    [Fact]
    public async Task NullArgumentCastToTypeNamedLikeKeywordAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Property { }
public class Target {
    public static string F(int i) { return ""int""; }
    public static string F(Property p) { return ""Property""; }
    public static string Run() { return F(null); }
}",
            @"Public Class [Property]
End Class

Public Class Target
    Public Shared Function F(i As Integer) As String
        Return ""int""
    End Function
    Public Shared Function F(p As [Property]) As String
        Return ""Property""
    End Function
    Public Shared Function Run() As String
        Return F(DirectCast(Nothing, [Property]))
    End Function
End Class");
    }

    [Fact]
    public async Task NullArgumentBesideAnonymousTypeStaysNothingAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Target {
    public static string F<T>(T a, T b) { return ""T""; }
    public static string F(int a, int b) { return ""int""; }
    public static string Run() { return F(new { X = 1 }, null); }
}",
            @"Public Class Target
    Public Shared Function F(Of T)(a As T, b As T) As String
        Return ""T""
    End Function
    Public Shared Function F(a As Integer, b As Integer) As String
        Return ""int""
    End Function
    Public Shared Function Run() As String
        Return F(New With {
            .X = 1
        }, Nothing)
    End Function
End Class");
    }

    [Fact]
    public async Task NullArgumentBesideTypeParameterOverloadAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class C<T> {
    public string Add(T x) { return ""T""; }
    public string Add(object o) { return ""object""; }
    public string M() { return Add(null); }
}",
            @"Public Class C(Of T)
    Public Function Add(x As T) As String
        Return ""T""
    End Function
    Public Function Add(o As Object) As String
        Return ""object""
    End Function
    Public Function M() As String
        Return Add(DirectCast(Nothing, Object))
    End Function
End Class");
    }

    [Fact]
    public async Task NullNamedArgumentMatchesParameterCaseInsensitivelyAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Target {
    public static string F(int value) { return ""int""; }
    public static string F(object Value) { return ""object""; }
    public static string Run() { return F(Value: null); }
}",
            @"Public Class Target
    Public Shared Function F(value As Integer) As String
        Return ""int""
    End Function
    Public Shared Function F(Value As Object) As String
        Return ""object""
    End Function
    Public Shared Function Run() As String
        Return F(Value:=DirectCast(Nothing, Object))
    End Function
End Class");
    }

    [Fact]
    public async Task NullInCollectionInitializerAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Collections;
public class Bag : IEnumerable {
    public string Last;
    public void Add(int i) { Last = ""int""; }
    public void Add(object o) { Last = ""object""; }
    public IEnumerator GetEnumerator() { return null; }
}
public class Usage {
    public string Run() { return new Bag { null }.Last; }
}",
            @"Imports System.Collections

Public Class Bag
    Implements IEnumerable
    Public Last As String
    Public Sub Add(i As Integer)
        Last = ""int""
    End Sub
    Public Sub Add(o As Object)
        Last = ""object""
    End Sub
    Public Function GetEnumerator() As IEnumerator Implements IEnumerable.GetEnumerator
        Return Nothing
    End Function
End Class

Public Class Usage
    Public Function Run() As String
        Return New Bag From {
            DirectCast(Nothing, Object)
        }.Last
    End Function
End Class");
    }

    [Fact]
    public async Task NullInTupleNotPassedToMemberStaysNothingAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Target {
    public static (string, bool) Run() {
        (string, int?) local = (null, null);
        return (null, false);
    }
}",
            @"Public Class Target
    Public Shared Function Run() As (String, Boolean)
        Dim local As (String, Integer?) = (Nothing, Nothing)
        Return (Nothing, False)
    End Function
End Class");
    }

    /// <summary>
    /// Roslyn's VB cast reducer throws for a cast of Nothing in these arguments, which left the whole file unsimplified
    /// </summary>
    [Fact]
    public async Task NullArgumentRoslynFindsNoParameterForAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public class Target {
    public event EventHandler Changed;
    public static string P(params string[] values) { return ""params""; }
    public static string Q(params string[] values) { return ""params""; }
    public static string Q(string s, int i) { return ""int""; }
    public static string T((string, int) pair) { return ""string""; }
    public static string T((int, int) pair) { return ""int""; }
    public static string U((string, int?) pair) { return ""single""; }
    public void Run(Action<string, object> callback) {
        Changed?.Invoke(this, null);
        if (Changed != null) Changed(this, default);
        callback?.Invoke(null, null);
        var chosen = P(""a"", null) + P(""a"", null, default) + Q(""a"", null) + string.Join("","", ""a"", null)
            + T((null, 1)) + U((null, null)) + U(((null), default));
    }
}",
            @"Imports System

Public Class Target
    Public Event Changed As EventHandler
    Public Shared Function P(ParamArray values As String()) As String
        Return ""params""
    End Function
    Public Shared Function Q(ParamArray values As String()) As String
        Return ""params""
    End Function
    Public Shared Function Q(s As String, i As Integer) As String
        Return ""int""
    End Function
    Public Shared Function T(pair As (String, Integer)) As String
        Return ""string""
    End Function
    Public Shared Function T(pair As (Integer, Integer)) As String
        Return ""int""
    End Function
    Public Shared Function U(pair As (String, Integer?)) As String
        Return ""single""
    End Function
    Public Sub Run(callback As Action(Of String, Object))
        RaiseEvent Changed(Me, Nothing)
        RaiseEvent Changed(Me, Nothing)
        callback?.Invoke(Nothing, Nothing)
        Dim chosen = P(""a"", Nothing) & P(""a"", Nothing, Nothing) & Q(""a"", DirectCast(Nothing, String)) & String.Join("","", ""a"", Nothing) & T((DirectCast(Nothing, String), 1)) & U((Nothing, Nothing)) & U((Nothing, Nothing))
    End Sub
End Class");
    }

    [Fact]
    public async Task DefaultLiteralInTupleKeepsItsTypeAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Target {
    public static (string, bool) Run() {
        return (default, false);
    }
}",
            @"Public Class Target
    Public Shared Function Run() As (String, Boolean)
        Return (DirectCast(Nothing, String), False)
    End Function
End Class");
    }

    [Fact]
    public async Task CastWithinConstructorArgumentSelectingOverloadIsKeptAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class P
{
    public P(int i) { }
    public P(long l) { }

    public static P Conditional(bool b, long l) { return new P(b ? (int)l : 0); }
}",
            @"Public Class P
    Public Sub New(i As Integer)
    End Sub
    Public Sub New(l As Long)
    End Sub

    Public Shared Function Conditional(b As Boolean, l As Long) As P
        Return New P(If(b, CInt(l), 0))
    End Function
End Class");
    }

    [Fact]
    public async Task RedundantCastInConstructorArgumentOperandKeepsItsParenthesesAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class P
{
    public P(int i) { }
    public P(long l) { }

    public static P Product(long a, long b, long c) { return new P((long)(a + b) * c); }
}",
            @"Public Class P
    Public Sub New(i As Integer)
    End Sub
    Public Sub New(l As Long)
    End Sub

    Public Shared Function Product(a As Long, b As Long, c As Long) As P
        Return New P((a + b) * c)
    End Function
End Class");
    }

    [Fact]
    public async Task CastSelectingConstructorOverloadAfterTryCastWithinArgumentIsKeptAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class P
{
    public P(object o, long l) { }
    public P(string s, int i) { }

    public static P As(bool b, object o, int i) { return new P(b ? o as string : null, (long)i); }
}",
            @"Public Class P
    Public Sub New(o As Object, l As Long)
    End Sub
    Public Sub New(s As String, i As Integer)
    End Sub

    Public Shared Function [As](b As Boolean, o As Object, i As Integer) As P
        Return New P(If(b, TryCast(o, String), Nothing), CLng(i))
    End Function
End Class");
    }

    [Fact]
    public async Task CastSelectingConstructorOverloadAfterCastOfCallWithoutArgumentsIsKeptAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class P
{
    public P(long a, long b) { }
    public P(int a, int b) { }

    static long GetL() { return 1; }
    public static P Call(bool b, int m) { return new P(b ? (int)GetL() : 0, (long)m); }
}",
            @"Public Class P
    Public Sub New(a As Long, b As Long)
    End Sub
    Public Sub New(a As Integer, b As Integer)
    End Sub

    Private Shared Function GetL() As Long
        Return 1
    End Function
    Public Shared Function [Call](b As Boolean, m As Integer) As P
        Return New P(If(b, CInt(GetL()), 0), CLng(m))
    End Function
End Class");
    }

    [Fact]
    public async Task CastInLambdaSelectingConstructorOverloadIsKeptAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

public class P
{
    public P(Func<int> f) { }
    public P(Func<long> f) { }

    public static P Expression(long l) { return new P(() => (int)l); }
    public static P Block(long l) { return new P(() => { Console.WriteLine(l); return (int)l; }); }
}

public class Q
{
    public Q(Func<long> f) { }

    public static Q Single(int i) { return new Q(() => (long)i); }
    static void Work() { }
    // No cast of the lambda may appear
    public static void Start() { new System.Threading.Thread(() => Work()).Start(); }
}",
            @"Imports System

Public Class P
    Public Sub New(f As Func(Of Integer))
    End Sub
    Public Sub New(f As Func(Of Long))
    End Sub

    Public Shared Function Expression(l As Long) As P
        Return New P(Function() CInt(l))
    End Function
    Public Shared Function Block(l As Long) As P
        Return New P(Function()
                         Console.WriteLine(l)
                         Return CInt(l)
                     End Function)
    End Function
End Class

Public Class Q
    Public Sub New(f As Func(Of Long))
    End Sub

    Public Shared Function [Single](i As Integer) As Q
        Return New Q(Function() i)
    End Function
    Private Shared Sub Work()
    End Sub
    ' No cast of the lambda may appear
    Public Shared Sub Start()
        Call New Threading.Thread(Sub() Work()).Start()
    End Sub
End Class");
    }

    [Fact]
    public async Task CastsSelectingConstructorOverloadTogetherKeepEnoughOfThemAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class P
{
    public P(int i) { }
    public P(long l) { }
    public static P Either(bool b, int x, int y) { return new P(b ? (long)x : (long)y); }
    public static P Sum(int x, int y) { return new P((long)x + (long)y); }
}

public class Q
{
    public Q(int a, int b) { }
    public Q(long a, long b) { }
    public static Q Both(int a, int b) { return new Q((long)a, (long)b); }
}

public class R
{
    public R(int a, long b, long c) { }
    public R(long a, int b, int c) { }
    public static R Mixed(long l, int a, int b) { return new R((int)l, (long)a, (long)b); }
}",
            @"Public Class P
    Public Sub New(i As Integer)
    End Sub
    Public Sub New(l As Long)
    End Sub
    Public Shared Function Either(b As Boolean, x As Integer, y As Integer) As P
        Return New P(If(b, x, CLng(y)))
    End Function
    Public Shared Function Sum(x As Integer, y As Integer) As P
        Return New P(x + CLng(y))
    End Function
End Class

Public Class Q
    Public Sub New(a As Integer, b As Integer)
    End Sub
    Public Sub New(a As Long, b As Long)
    End Sub
    Public Shared Function Both(a As Integer, b As Integer) As Q
        Return New Q(a, CLng(b))
    End Function
End Class

Public Class R
    Public Sub New(a As Integer, b As Long, c As Long)
    End Sub
    Public Sub New(a As Long, b As Integer, c As Integer)
    End Sub
    Public Shared Function Mixed(l As Long, a As Integer, b As Integer) As R
        Return New R(CInt(l), a, CLng(b))
    End Function
End Class");
    }

    /// <summary>
    /// Roslyn's VB cast reducer removes a cast from a constructor argument without checking which constructor is then called
    /// </summary>
    [Fact]
    public async Task ConstructorArgumentCastKeepsConstructorAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public class Target {
    public Target(int i) { }
    public Target(object o) { }
    public Target(string s, string t) { }
    public Target(string s, int i) { }
    public static object Run(int i, object o) {
        var fromNull = new Target(null);
        Target targetTyped = new(null);
        var fromCast = new Target((object)i);
        var fromLong = new Target((long)i);
        var withoutOtherChoice = new Target(o) ?? new Target((int)i) ?? new Target((string)null, 1);
        return new Target((object)i).ToString() + new Exception(""message"", null).Message + new Uri(null);
    }
}",
            @"Imports System

Public Class Target
    Public Sub New(i As Integer)
    End Sub
    Public Sub New(o As Object)
    End Sub
    Public Sub New(s As String, t As String)
    End Sub
    Public Sub New(s As String, i As Integer)
    End Sub
    Public Shared Function Run(i As Integer, o As Object) As Object
        Dim fromNull = New Target(DirectCast(Nothing, Object))
        Dim targetTyped As Target = New Target(DirectCast(Nothing, Object))
        Dim fromCast = New Target(CObj(i))
        Dim fromLong = New Target(CLng(i))
        Dim withoutOtherChoice = If(New Target(o), If(New Target(i), New Target(Nothing, 1)))
        Return New Target(CObj(i)).ToString() & New Exception(""message"", Nothing).Message & New Uri(Nothing).ToString()
    End Function
End Class");
    }

    [Fact]
    public async Task NullForgivingNullArgumentKeepsOverloadAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
using System.Collections;
public class A : Attribute {
    public A(int i) { }
    public A(object o) { }
}
public class Bag : IEnumerable {
    public void Add(int i) { }
    public void Add(object o) { }
    public IEnumerator GetEnumerator() { return null!; }
}
public class Target {
    public Target(int i) { }
    public Target(object o) { }
    public Target(string s, string t) : this(null!) { }
    public event Action<object> Changed;
    public static string F(int i) { return ""int""; }
    public static string F(object o) { return ""object""; }
    public string M(int i) { return ""int""; }
    public string M(object o) { return ""object""; }
    public static string T((int, int) t) { return ""int""; }
    public static string T((object, int) t) { return ""object""; }
    public static string Single(string s) { return s; }
    [A(null!)]
    public string Run(Target x) {
        Changed?.Invoke(null!);
        var bag = new Bag { null! };
        return F(null!) + F((null)!) + F((null!)) + F(default!) + new Target(null!).ToString() + x?.M(null!) + T((null!, 1)) + Single(null!);
    }
}",
            @"Imports System
Imports System.Collections

Public Class A
    Inherits Attribute
    Public Sub New(i As Integer)
    End Sub
    Public Sub New(o As Object)
    End Sub
End Class

Public Class Bag
    Implements IEnumerable
    Public Sub Add(i As Integer)
    End Sub
    Public Sub Add(o As Object)
    End Sub
    Public Function GetEnumerator() As IEnumerator Implements IEnumerable.GetEnumerator
        Return Nothing
    End Function
End Class

Public Class Target
    Public Sub New(i As Integer)
    End Sub
    Public Sub New(o As Object)
    End Sub
    Public Sub New(s As String, t As String)
        Me.New(DirectCast(Nothing, Object))
    End Sub
    Public Event Changed As Action(Of Object)
    Public Shared Function F(i As Integer) As String
        Return ""int""
    End Function
    Public Shared Function F(o As Object) As String
        Return ""object""
    End Function
    Public Function M(i As Integer) As String
        Return ""int""
    End Function
    Public Function M(o As Object) As String
        Return ""object""
    End Function
    Public Shared Function T(pT As (Integer, Integer)) As String
        Return ""int""
    End Function
    Public Shared Function T(pT As (Object, Integer)) As String
        Return ""object""
    End Function
    Public Shared Function [Single](s As String) As String
        Return s
    End Function
    <A(DirectCast(Nothing, Object))>
    Public Function Run(x As Target) As String
        RaiseEvent Changed(Nothing)
        Dim bag = New Bag From {
            DirectCast(Nothing, Object)
        }
        Return F(DirectCast(Nothing, Object)) & F(DirectCast(Nothing, Object)) & F(DirectCast(Nothing, Object)) & F(Nothing) & New Target(CObj(Nothing)).ToString() & x?.M(DirectCast(Nothing, Object)) & T((DirectCast(Nothing, Object), 1)) & [Single](Nothing)
    End Function
End Class");
    }

    [Fact]
    public async Task NullAttributeArgumentKeepsOverloadAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public class A : Attribute {
    public string Name;
    public A(int i) { }
    public A(object o) { }
    public A(string s, Type t) { }
    public A(int i, params string[] values) { }
}
[A(null)]
public class C1 { }
[A(null, null)]
public class C2 { }
[A(null, Name = null)]
public class C3 { }
[Obsolete(null)]
public class C4 { }
[A(1, ""a"", null)]
public class C5 { }",
            @"Imports System

Public Class A
    Inherits Attribute
    Public Name As String
    Public Sub New(i As Integer)
    End Sub
    Public Sub New(o As Object)
    End Sub
    Public Sub New(s As String, t As Type)
    End Sub
    Public Sub New(i As Integer, ParamArray values As String())
    End Sub
End Class

<A(DirectCast(Nothing, Object))>
Public Class C1
End Class

<A(Nothing, DirectCast(Nothing, Type))>
Public Class C2
End Class

<A(DirectCast(Nothing, Object), Name:=Nothing)>
Public Class C3
End Class

<Obsolete(Nothing)>
Public Class C4
End Class

<A(1, ""a"", Nothing)>
Public Class C5
End Class");
    }

    [Fact]
    public async Task NullArgumentsKeepOnlyTheCastsNeededAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Target {
    public Target(string s, string t) { }
    public Target(string s, int i) { }
    public Target(int i, string s, string t) { }
    public Target(object o, string s, string t) { }
    public Target(string s, string t, string u, string v) { }
    public Target(int i, string t, string u, string v) { }
    public Target(string s, int i, string u, string v) { }
    public static string LastNeedsCast(string s, string t) { return ""string""; }
    public static string LastNeedsCast(string s, int i) { return ""int""; }
    public static string FirstNeedsCast(int i, string s, string t) { return ""int""; }
    public static string FirstNeedsCast(object o, string s, string t) { return ""object""; }
    public static string BothNeedCast(string s, string t, string u, string v) { return ""string""; }
    public static string BothNeedCast(int i, string t, string u, string v) { return ""int first""; }
    public static string BothNeedCast(string s, int i, string u, string v) { return ""int second""; }
    public static string Expanded(params string[] values) { return ""params""; }
    public static string Expanded(string s, string t, int i, int j) { return ""int""; }
    public static object Run() {
        var constructed = new Target(null, null) ?? new Target(null, null, null) ?? new Target(null, null, null, null);
        return LastNeedsCast(null, null) + FirstNeedsCast(null, null, null) + BothNeedCast(null, null, null, null) + Expanded(""a"", null, null, null);
    }
}",
            @"Public Class Target
    Public Sub New(s As String, t As String)
    End Sub
    Public Sub New(s As String, i As Integer)
    End Sub
    Public Sub New(i As Integer, s As String, t As String)
    End Sub
    Public Sub New(o As Object, s As String, t As String)
    End Sub
    Public Sub New(s As String, t As String, u As String, v As String)
    End Sub
    Public Sub New(i As Integer, t As String, u As String, v As String)
    End Sub
    Public Sub New(s As String, i As Integer, u As String, v As String)
    End Sub
    Public Shared Function LastNeedsCast(s As String, t As String) As String
        Return ""string""
    End Function
    Public Shared Function LastNeedsCast(s As String, i As Integer) As String
        Return ""int""
    End Function
    Public Shared Function FirstNeedsCast(i As Integer, s As String, t As String) As String
        Return ""int""
    End Function
    Public Shared Function FirstNeedsCast(o As Object, s As String, t As String) As String
        Return ""object""
    End Function
    Public Shared Function BothNeedCast(s As String, t As String, u As String, v As String) As String
        Return ""string""
    End Function
    Public Shared Function BothNeedCast(i As Integer, t As String, u As String, v As String) As String
        Return ""int first""
    End Function
    Public Shared Function BothNeedCast(s As String, i As Integer, u As String, v As String) As String
        Return ""int second""
    End Function
    Public Shared Function Expanded(ParamArray values As String()) As String
        Return ""params""
    End Function
    Public Shared Function Expanded(s As String, t As String, i As Integer, j As Integer) As String
        Return ""int""
    End Function
    Public Shared Function Run() As Object
        Dim constructed = If(New Target(Nothing, DirectCast(Nothing, String)), If(New Target(DirectCast(Nothing, Object), Nothing, Nothing), New Target(DirectCast(Nothing, String), DirectCast(Nothing, String), Nothing, Nothing)))
        Return LastNeedsCast(Nothing, DirectCast(Nothing, String)) & FirstNeedsCast(DirectCast(Nothing, Object), Nothing, Nothing) & BothNeedCast(DirectCast(Nothing, String), DirectCast(Nothing, String), Nothing, Nothing) & Expanded(""a"", Nothing, Nothing, DirectCast(Nothing, String))
    End Function
End Class");
    }

    /// <summary>
    /// Roslyn reduces Usage.Target.F to a name that binds to the local declared after it (BC32000, which isn't this test's subject).
    /// Its cast reducer then finds no parameter for the argument of a call that bound before the reduction, and throws for a cast of Nothing.
    /// </summary>
    [Fact]
    public async Task NullArgumentOfCallThatStopsBindingDuringReductionAsync() {
        var convertedCode = await ConvertAsync<CSToVBConversion>(@"public class Usage {
    public class Target {
        public static string F(string s, string t) { return ""string""; }
        public static string F(string s, int i) { return ""int""; }
    }
    public static string Run() {
        var chosen = Target.F(null, null);
        var target = new Target();
        return chosen;
    }
}");

        Assert.DoesNotContain("reduction failed", convertedCode);
        Assert.Contains("Dim chosen = Target.F(Nothing, DirectCast(Nothing, String))", convertedCode);
    }

    /// <summary>
    /// The conversion puts a second cast around a cast in a constructor argument of an expression it expands (here the receiver of ToString)
    /// </summary>
    [Fact]
    public async Task ConstructorArgumentNestedCastsAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Text;
public class Target {
    public Target(string s) { }
    public Target(object o) { }
    public Target(int i) { }
    public static string Run(object o, string s, int i, long l) {
        var sameTypeTwice = new StringBuilder((string)o).ToString() + new Target(o as string).ToString() + new Target((object)s.Trim()).ToString() + new Target((object)i).ToString();
        var outerChoosesConstructor = new Target((object)(string)o).ToString() + new Target((object)(int)l).ToString();
        var notExpanded = new Target((object)(string)o) ?? new Target((object)(int)l) ?? new Target((string)s);
        return sameTypeTwice + outerChoosesConstructor;
    }
}",
            @"Imports System.Text

Public Class Target
    Public Sub New(s As String)
    End Sub
    Public Sub New(o As Object)
    End Sub
    Public Sub New(i As Integer)
    End Sub
    Public Shared Function Run(o As Object, s As String, i As Integer, l As Long) As String
        Dim sameTypeTwice = New StringBuilder(CStr(o)).ToString() & New Target(TryCast(o, String)).ToString() & New Target(CObj(s.Trim())).ToString() & New Target(CObj(i)).ToString()
        Dim outerChoosesConstructor = New Target(CObj(CStr(o))).ToString() & New Target(CObj(CInt(l))).ToString()
        Dim notExpanded = If(New Target(CObj(CStr(o))), If(New Target(CObj(CInt(l))), New Target(s)))
        Return sameTypeTwice & outerChoosesConstructor
    End Function
End Class");
    }

    /// <summary>
    /// The VB calls don't bind here, because a nullable reference type is converted to String? (BC33101).
    /// A null needs no type where there's no other member for it to choose, whatever the VB binds to.
    /// </summary>
    [Fact]
    public async Task NullArgumentOfCallThatDoesNotBindInVbAsync() {
        var convertedCode = await ConvertAsync<CSToVBConversion>(@"#nullable enable
using System.Collections.Generic;
public class Base {
    public Base(string? s) { }
}
public class Target : Base {
    public Target(string? s) : base(null) { }
    public static string OnlyOne(string? s) { return ""one""; }
    public static string ByArity(string? s) { return ""one""; }
    public static string ByArity(string? s, int i) { return ""two""; }
    public string this[string? s] { get { return ""indexer""; } }
    public static string Run(Target t) {
        var created = new Target(null);
        var list = new List<string?> { null };
        var dictionary = new Dictionary<string, string?> { { ""a"", null } };
        return OnlyOne(null) + Target.OnlyOne(null) + t[null] + ByArity(null) + ByArity(null, 1) + OnlyOne(default);
    }
}");

        Assert.DoesNotContain("reduction failed", convertedCode);
        Assert.DoesNotContain("DirectCast(Nothing", convertedCode);
        Assert.DoesNotContain("CType(Nothing", convertedCode);
    }

    [Fact]
    public async Task NullArgumentWhereReceiverTypeDecidesTheCandidatesAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public class Base {
    public string Inherited(object o) { return ""object""; }
    public static string Shared(object o) { return ""object""; }
}
public class Target : Base {
    public string Inherited(int i) { return ""int""; }
    public static string Shared(int i, int j = 0) { return ""int""; }
    public string byCase(object o) { return ""object""; }
    public string ByCase(int i) { return ""int""; }
    public string Run(Func<string, string> callback, Base b) {
        return Inherited(null) + this.Inherited(null) + b.Inherited(null) + Shared(null) + Base.Shared(null) + callback(null) + byCase(null);
    }
}",
            @"Imports System

Public Class Base
    Public Function Inherited(o As Object) As String
        Return ""object""
    End Function
    Public Shared Function [Shared](o As Object) As String
        Return ""object""
    End Function
End Class

Public Class Target
    Inherits Base
    Public Overloads Function Inherited(i As Integer) As String
        Return ""int""
    End Function
    Public Shared Overloads Function [Shared](i As Integer, Optional j As Integer = 0) As String
        Return ""int""
    End Function
    Public Function byCase(o As Object) As String
        Return ""object""
    End Function
    Public Function ByCase(i As Integer) As String
        Return ""int""
    End Function
    Public Function Run(callback As Func(Of String, String), b As Base) As String
        Return MyBase.Inherited(Nothing) & Inherited(DirectCast(Nothing, Object)) & b.Inherited(Nothing) & Base.Shared(Nothing) & Base.Shared(Nothing) & callback(Nothing) & byCase(DirectCast(Nothing, Object))
    End Function
End Class");
    }

    [Fact]
    public async Task NullArgumentInConditionalAccessChainAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public class Target {
    public EventHandler Handler;
    public Target Next;
    public string Needed(int i) { return ""int""; }
    public string Needed(object o) { return ""object""; }
    public string NotNeeded(string s) { return ""string""; }
    public string NotNeeded(object o) { return ""object""; }
    public string Run(Target t) {
        t?.Handler?.Invoke(this, null);
        return t?.Next?.Needed(null) + t?.Next?.NotNeeded(null) + t?.Next.Next?.NotNeeded(null) + t.Next?.Next.NotNeeded(null);
    }
}",
            @"Imports System

Public Class Target
    Public Handler As EventHandler
    Public [Next] As Target
    Public Function Needed(i As Integer) As String
        Return ""int""
    End Function
    Public Function Needed(o As Object) As String
        Return ""object""
    End Function
    Public Function NotNeeded(s As String) As String
        Return ""string""
    End Function
    Public Function NotNeeded(o As Object) As String
        Return ""object""
    End Function
    Public Function Run(t As Target) As String
        t?.Handler?.Invoke(Me, Nothing)
        Return t?.Next?.Needed(DirectCast(Nothing, Object)) & t?.Next?.NotNeeded(Nothing) & t?.Next.Next?.NotNeeded(Nothing) & t.Next?.Next.NotNeeded(Nothing)
    End Function
End Class");
    }
}