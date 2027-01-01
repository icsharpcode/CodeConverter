using System.Threading.Tasks;
using ICSharpCode.CodeConverter.Tests.TestRunners;
using Xunit;

namespace ICSharpCode.CodeConverter.Tests.CSharp;

public class SpecialConversionTests : ConverterTestBase
{
    [Fact]
    public async Task RaiseEventAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Class TestClass
    Private Event MyEvent As EventHandler

    Private Sub TestMethod()
        RaiseEvent MyEvent(Me, EventArgs.Empty)
    End Sub
End Class", @"using System;

internal partial class TestClass
{
    private event EventHandler MyEvent;

    private void TestMethod()
    {
        MyEvent?.Invoke(this, EventArgs.Empty);
    }
}");
    }

    [Fact]
    public async Task TestCustomEventAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Class TestClass45
    Private Event backingField As EventHandler

    Public Custom Event MyEvent As EventHandler
        AddHandler(ByVal value As EventHandler)
            AddHandler Me.backingField, value
        End AddHandler
        RemoveHandler(ByVal value As EventHandler)
            RemoveHandler Me.backingField, value
        End RemoveHandler
        RaiseEvent(ByVal sender As Object, ByVal e As System.EventArgs)
            Console.WriteLine(""Event Raised"")
        End RaiseEvent
    End Event ' RaiseEvent moves outside this block

    Public Sub RaiseCustomEvent()
        RaiseEvent MyEvent(Me, EventArgs.Empty)
    End Sub
End Class", @"using System;

internal partial class TestClass45
{
    private event EventHandler backingField;

    public event EventHandler MyEvent
    {
        add
        {
            backingField += value;
        }
        remove
        {
            backingField -= value;
        }
    } // RaiseEvent moves outside this block
    void OnMyEvent(object sender, EventArgs e)
    {
        Console.WriteLine(""Event Raised"");
    }

    public void RaiseCustomEvent()
    {
        OnMyEvent(this, EventArgs.Empty);
    }
}");
    }

    [Fact]
    public async Task TestCustomEventWithParameterlessRaiseEventWithoutParenthesesAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Class TestClass
    Public Delegate Sub Callback()
    Private Event backingField As Callback

    Public Custom Event MyEvent As Callback
        AddHandler(ByVal value As Callback)
            AddHandler Me.backingField, value
        End AddHandler
        RemoveHandler(ByVal value As Callback)
            RemoveHandler Me.backingField, value
        End RemoveHandler
        RaiseEvent
            Console.WriteLine(""Event Raised"")
        End RaiseEvent
    End Event ' RaiseEvent moves outside this block

    Public Sub RaiseCustomEvent()
        RaiseEvent MyEvent()
    End Sub
End Class", @"using System;

internal partial class TestClass
{
    public delegate void Callback();
    private event Callback backingField;

    public event Callback MyEvent
    {
        add
        {
            backingField += value;
        }
        remove
        {
            backingField -= value;
        }
    } // RaiseEvent moves outside this block
    void OnMyEvent()
    {
        Console.WriteLine(""Event Raised"");
    }

    public void RaiseCustomEvent()
    {
        OnMyEvent();
    }
}");
    }

    [Fact]
    public async Task TestFullWidthCharacterCustomEventAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Ｃｌａｓｓ　ＴｅｓｔＣｌａｓｓ４５
　　　　Ｐｒｉｖａｔｅ　Ｅｖｅｎｔ　ｂａｃｋｉｎｇＦｉｅｌｄ　Ａｓ　EventHandler

　　　　Ｐｕｂｌｉｃ　Ｃｕｓｔｏｍ　Ｅｖｅｎｔ　ＭｙＥｖｅｎｔ　Ａｓ　EventHandler
　　　　　　　　ＡｄｄＨａｎｄｌｅｒ（ＢｙＶａｌ　ｖａｌｕｅ　Ａｓ　EventHandler）
　　　　　　　　　　　　ＡｄｄＨａｎｄｌｅｒ　Ｍｅ．ｂａｃｋｉｎｇＦｉｅｌｄ，　ｖａｌｕｅ
　　　　　　　　Ｅｎｄ　ＡｄｄＨａｎｄｌｅｒ
　　　　　　　　ＲｅｍｏｖｅＨａｎｄｌｅｒ（ＢｙＶａｌ　ｖａｌｕｅ　Ａｓ　EventHandler）
　　　　　　　　　　　　ＲｅｍｏｖｅＨａｎｄｌｅｒ　Ｍｅ．ｂａｃｋｉｎｇＦｉｅｌｄ，　ｖａｌｕｅ
　　　　　　　　Ｅｎｄ　ＲｅｍｏｖｅＨａｎｄｌｅｒ
　　　　　　　　ＲａｉｓｅＥｖｅｎｔ（ＢｙＶａｌ　ｓｅｎｄｅｒ　Ａｓ　Ｏｂｊｅｃｔ，　ＢｙＶａｌ　ｅ　Ａｓ　System.EventArgs）
　　　　　　　　　　　　Console．WriteLine（”Ｅｖｅｎｔ　Ｒａｉｓｅｄ”）
　　　　　　　　Ｅｎｄ　ＲａｉｓｅＥｖｅｎｔ
　　　　Ｅｎｄ　Ｅｖｅｎｔ　’　ＲａｉｓｅＥｖｅｎｔ　ｍｏｖｅｓ　ｏｕｔｓｉｄｅ　ｔｈｉｓ　ｂｌｏｃｋ 'Workaround test code not noticing ’ symbol

　　　　Ｐｕｂｌｉｃ　Ｓｕｂ　ＲａｉｓｅＣｕｓｔｏｍＥｖｅｎｔ（）
　　　　　　　　ＲａｉｓｅＥｖｅｎｔ　ＭｙＥｖｅｎｔ（Ｍｅ，　EventArgs.Empty）
　　　　Ｅｎｄ　Ｓｕｂ
Ｅｎｄ　Ｃｌａｓｓ", @"using System;

internal partial class ＴｅｓｔＣｌａｓｓ４５
{
    private event EventHandler ｂａｃｋｉｎｇＦｉｅｌｄ;

    public event EventHandler ＭｙＥｖｅｎｔ
    {
        add
        {
            ｂａｃｋｉｎｇＦｉｅｌｄ += value;
        }
        remove
        {
            ｂａｃｋｉｎｇＦｉｅｌｄ -= value;
        }
    } // ＲａｉｓｅＥｖｅｎｔ　ｍｏｖｅｓ　ｏｕｔｓｉｄｅ　ｔｈｉｓ　ｂｌｏｃｋ 'Workaround test code not noticing ’ symbol
    void OnＭｙＥｖｅｎｔ(object ｓｅｎｄｅｒ, EventArgs ｅ)
    {
        Console.WriteLine(""Ｅｖｅｎｔ　Ｒａｉｓｅｄ"");
    }

    public void ＲａｉｓｅＣｕｓｔｏｍＥｖｅｎｔ()
    {
        OnＭｙＥｖｅｎｔ(this, EventArgs.Empty);
    }
}");
    }

    [Fact]
    public async Task HexAndBinaryLiteralsAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Class Test
    Public CR As Integer = &HD * &B1
End Class", @"
internal partial class Test
{
    public int CR = 0xD * 0b1;
}");
    }

    [Fact]
    public async Task HexAndBinaryLiterals754Async()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Class Test754
    Private value As Integer = &H80000000
    Private value2 As Integer = &HF1234567
    Private value3 As Short = &HFFFFS
    Private value4 As Integer = &B11111111_11111111_11111111_00000000
    Private value5 As Object = CLng(&HFFFFFFFF) ' An Integer literal, so -1, boxed as a Long
    Private value6 As Object = &O177777S
End Class", @"
internal partial class Test754
{
    private int value = unchecked((int)0x80000000);
    private int value2 = unchecked((int)0xF1234567);
    private short value3 = unchecked((short)0xFFFF);
    private int value4 = unchecked((int)0b11111111_11111111_11111111_00000000);
    private object value5 = (long)unchecked((int)0xFFFFFFFF); // An Integer literal, so -1, boxed as a Long
    private object value6 = unchecked((short)0xFFFF);
}");
    }

    [Fact]
    public async Task Issue483_HexAndBinaryLiteralsAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Public Class Issue483
    Public Test1 as Integer = &H7A
    Public Test2 as Integer = &H7B
    Public Test3 as Integer = &H7C
    Public Test4 as Integer = &H7D
    Public Test5 as Integer = &H7E
    Public Test6 as Integer = &H7F
End Class", @"
public partial class Issue483
{
    public int Test1 = 0x7A;
    public int Test2 = 0x7B;
    public int Test3 = 0x7C;
    public int Test4 = 0x7D;
    public int Test5 = 0x7E;
    public int Test6 = 0x7F;
}");
    }

    [Fact]
    public async Task Issue544_AssignUsingMidAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"Public Class Issue483
    Private Function numstr(ByVal aDouble As Double) As String
        Dim str_Txt As String = Format(aDouble, ""0.000000"")
        Mid(str_Txt, Len(str_Txt) - 6, 1) = "".""
        Mid(str_Txt, Len(str_Txt) - 6) = "".""
        Mid(str_Txt, Len(str_Txt) - 6) = aDouble
        Console.WriteLine(aDouble)
        If aDouble > 5.0 Then Mid(str_Txt, Len(str_Txt) - 6) = numstr(aDouble - 1.0)
        Return str_Txt
    End Function
End Class", @"using System;
using Microsoft.VisualBasic; // Install-Package Microsoft.VisualBasic
using Microsoft.VisualBasic.CompilerServices; // Install-Package Microsoft.VisualBasic

public partial class Issue483
{
    private string numstr(double aDouble)
    {
        string str_Txt = Strings.Format(aDouble, ""0.000000"");
        StringType.MidStmtStr(ref str_Txt, Strings.Len(str_Txt) - 6, 1, ""."");
        StringType.MidStmtStr(ref str_Txt, Strings.Len(str_Txt) - 6, ""."".Length, ""."");
        StringType.MidStmtStr(ref str_Txt, Strings.Len(str_Txt) - 6, aDouble.ToString().Length, aDouble.ToString());
        Console.WriteLine(aDouble);
        if (aDouble > 5.0d)
        {
            var midTmp = numstr(aDouble - 1.0d);
            StringType.MidStmtStr(ref str_Txt, Strings.Len(str_Txt) - 6, midTmp.Length, midTmp);
        }
        return str_Txt;
    }
}");
    }

    [Fact]
    public async Task Issue1147_LargeNumericHexLiteralsAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(
            @"
Public Class Issue1147
    Private Const LargeUInt As UInteger = &HFFFFFFFEUI
    Private Const LargeULong As ULong = &HFFFFFFFFFFFFFFFEUL
    Private Const LargeInt As Integer = &HFFFFFFFE
    Private Const LargeLong As Long = &HFFFFFFFFFFFFFFFEL
End Class", @"
public partial class Issue1147
{
    private const uint LargeUInt = 0xFFFFFFFEU;
    private const ulong LargeULong = 0xFFFFFFFFFFFFFFFEUL;
    private const int LargeInt = unchecked((int)0xFFFFFFFE);
    private const long LargeLong = unchecked((long)0xFFFFFFFFFFFFFFFE);
}");
    }


    [Fact]
    public async Task TestConstCharacterConversionsAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Imports System.Data

Class TestConstCharacterConversions
    Function GetItem(dr As DataRow) As Object
        Const a As String = Chr(7)
        Const b As String = ChrW(8)
        Const t As String = Chr(9)
        Const n As String = ChrW(10)
        Const v As String = Chr(11)
        Const f As String = ChrW(12)
        Const r As String = Chr(13)
        Const x As String = Chr(14)
        Const 字 As String = ChrW(&H5B57)
   End Function
End Class", @"using System.Data;

internal partial class TestConstCharacterConversions
{
    public object GetItem(DataRow dr)
    {
        const string a = ""\a"";
        const string b = ""\b"";
        const string t = ""\t"";
        const string n = ""\n"";
        const string v = ""\v"";
        const string f = ""\f"";
        const string r = ""\r"";
        const string x = ""\u000e"";
        const string 字 = ""字"";
        return default;
    }
}");
    }

    [Fact]
    public async Task TestNonConstCharacterConversionsAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"
Class TestConversions
    Sub Test(b as Byte)
        Dim x = Chr(b)
        Dim y = ChrW(b)
        Select Case ""y""
            Case ""x"" & Chr(200) ' Depends on the culture
            Case LCase(""A""c) & ""!"" ' Not VB's function
        End Select
   End Sub
   Function LCase(c As Char) As Char
        Return ""z""c
   End Function
End Class", @"using Microsoft.VisualBasic; // Install-Package Microsoft.VisualBasic

internal partial class TestConversions
{
    public void Test(byte b)
    {
        char x = Strings.Chr(b);
        char y = Strings.ChrW(b);
        switch (""y"")
        {
            case var @case when @case == ""x"" + Strings.Chr(200): // Depends on the culture
                break;
            case var case1 when case1 == LCase('A') + ""!"": // Not VB's function
                break;
        }
    }
    public char LCase(char c)
    {
        return 'z';
    }
}");
    }

    [Fact]
    public async Task TestNonVisualBasicChrMethodConversionsAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"
Class TestConversions
    Sub Test()
        Dim a As String
        a = Chr(2)
        a = Me.Chr(2)
        a = Strings.Chr(2)
        a = Microsoft.VisualBasic.Strings.Chr(2)
        a = Microsoft.VisualBasic.Chr(2)
    End Sub

    Sub TestW()
        Dim a As String
        a = ChrW(2)
        a = Me.ChrW(2)
        a = Strings.ChrW(2)
        a = Microsoft.VisualBasic.Strings.ChrW(2)
        a = Microsoft.VisualBasic.ChrW(2)
    End Sub

    Function Chr(o As Object) As Char
        Return Microsoft.VisualBasic.Chr(o)
    End Function

    Function ChrW(o As Object) As Char
        Return Microsoft.VisualBasic.ChrW(o)
    End Function
End Class", @"using Microsoft.VisualBasic; // Install-Package Microsoft.VisualBasic
using Microsoft.VisualBasic.CompilerServices; // Install-Package Microsoft.VisualBasic

internal partial class TestConversions
{
    public void Test()
    {
        string a;
        a = Conversions.ToString(Chr(2));
        a = Conversions.ToString(Chr(2));
        a = ""\u0002"";
        a = ""\u0002"";
        a = ""\u0002"";
    }

    public void TestW()
    {
        string a;
        a = Conversions.ToString(ChrW(2));
        a = Conversions.ToString(ChrW(2));
        a = ""\u0002"";
        a = ""\u0002"";
        a = ""\u0002"";
    }

    public char Chr(object o)
    {
        return Strings.Chr(Conversions.ToInteger(o));
    }

    public char ChrW(object o)
    {
        return Strings.ChrW(Conversions.ToInteger(o));
    }
}");
    }

    [Fact]
    public async Task UsingBoolInToExpressionAsync()
    {
        // Beware, this will never enter the loop, it's buggy input due to the "i <", but it compiles and runs, so the output should too (and do the same thing)
        await TestConversionVisualBasicToCSharpAsync(@"Public Class C
    Public Sub M(OldWords As String(), NewWords As String(), HTMLCode As String)
        For i As Integer = 0 To i < OldWords.Length - 1
            HTMLCode = HTMLCode.Replace(OldWords(i), NewWords(i))
        Next i
    End Sub
End Class", @"using Microsoft.VisualBasic.CompilerServices; // Install-Package Microsoft.VisualBasic

public partial class C
{
    public void M(string[] OldWords, string[] NewWords, string HTMLCode)
    {
        for (int i = 0, loopTo = Conversions.ToInteger(i < OldWords.Length - 1); i <= loopTo; i++)
            HTMLCode = HTMLCode.Replace(OldWords[i], NewWords[i]);
    }
}");
    }

    [Fact]
    public async Task StringOperatorsAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"     Sub DummyMethod(target As String)
        If target < ""Z""c OrElse New Char(){} <= target OrElse target = """" OrElse target <> """" OrElse target >= New Char(){} OrElse target > """" Then
            Console.WriteLine(""It must be one of those"")
        End If
    End Sub", @"public void DummyMethod(string target)
{
    if (Operators.CompareString(target, 'Z'.ToString(), false) < 0 || Operators.CompareString(new string(new char[] { }), target, false) <= 0 || string.IsNullOrEmpty(target) || !string.IsNullOrEmpty(target) || Operators.CompareString(target, new string(new char[] { }), false) >= 0 || Operators.CompareString(target, """", false) > 0)
    {
        Console.WriteLine(""It must be one of those"");
    }
}");
    }
}