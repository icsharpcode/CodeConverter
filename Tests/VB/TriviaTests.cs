using System.Threading.Tasks;
using ICSharpCode.CodeConverter.Tests.TestRunners;
using Xunit;

namespace ICSharpCode.CodeConverter.Tests.VB;

public class TriviaTests : ConverterTestBase
{
    [Fact]
    public async Task MethodWithCommentsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
using System.Diagnostics; //Using statement

//blank line

namespace ANamespace //namespace
{ // Block start - namespace
    /// <summary>
    /// class xml doc
    /// </summary>
    class CommentTestClass //Don't rename
    { //Keep this method at the top
        /// <summary>
        /// method xml doc
        /// </summary>
        public void TestMethod<T, T2, T3>(out T argument, ref T2 argument2, T3 argument3) where T : class where T2 : struct //Only for structs
        { // Block start - method
    #if true //IfDirective keeps comments
            argument = null; //1
    #region Arg2
            argument2 = default(T2); //2
    #endregion // EndRegion loses comments
            if (argument != null) //never
            { // Block start - if
             // leading trivia for the next line
                Debug.WriteLine(1); // Check debug window
                Debug.WriteLine(2);
            } //argument1 != null
            argument3 = default(T3); //3
    #else //ElseDirective keeps comments
            argument = new object();
    #endif //EndIfDirective keeps comments
            Console.Write(3);
        } //End of method
    } //End of class
}
// Last line comment", @"Imports System
Imports System.Diagnostics 'Using statement
Imports System.Runtime.InteropServices

'blank line

Namespace ANamespace 'namespace
    ' Block start - namespace
    ''' <summary>
    ''' class xml doc
    ''' </summary>
    Friend Class CommentTestClass 'Don't rename
        'Keep this method at the top
        ''' <summary>
        ''' method xml doc
        ''' </summary>
        Public Sub TestMethod(Of T As Class, T2 As Structure, T3)(<Out> ByRef argument As T, ByRef argument2 As T2, argument3 As T3) 'Only for structs
            ' Block start - method
#If True 'IfDirective keeps comments
            argument = Nothing '1
#Region ""Arg2""
            argument2 = Nothing '2
#End Region
            If argument IsNot Nothing Then 'never
                ' Block start - if
                ' leading trivia for the next line
                Debug.WriteLine(1) ' Check debug window
                Debug.WriteLine(2)
            End If 'argument1 != null
            argument3 = Nothing '3
#Else 'ElseDirective keeps comments
            argument = new object();
#End If 'EndIfDirective keeps comments
            Console.Write(3)
        End Sub 'End of method
    End Class 'End of class
End Namespace
' Last line comment");
    }

    [Fact]
    public async Task ConditionalDirectivesKeepTrailingCommentsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
#if !UNDEFINED_SYMBOL //if comment
    public const bool UseAsync = true;
#elif OTHER_SYMBOL //elif comment
#else //else comment
#endif //endif comment
#if !UNDEFINED_SYMBOL//no space
#if !OTHER_SYMBOL // nested
    public const bool Nested = true;
#endif // nested endif
#endif//no space
}", @"Friend Class TestClass
#If Not UNDEFINED_SYMBOL 'if comment
    Public Const UseAsync As Boolean = True

#ElseIf OTHER_SYMBOL 'elif comment
#Else 'else comment
#End If 'endif comment
#If Not UNDEFINED_SYMBOL'no space
#If Not OTHER_SYMBOL ' nested
    Public Const Nested As Boolean = True

#End If ' nested endif
#End If'no space
End Class");
    }

    [Fact]
    public async Task TrailingAndEndOfFileLineCommentsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"//leading
namespace ANamespace //namespace
{ // start of block - namespace
} //end namespace
// Last line comment", @"'leading
Namespace ANamespace 'namespace
    ' start of block - namespace
End Namespace 'end namespace

' Last line comment");
    }

    [Fact]
    public async Task BlankLinesWithinStatementAreDroppedAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

[Obsolete(""x"")]

[Serializable]

class TestClass
{
    [Obsolete]

    public int TestMethod([Optional]

        int p)
    {
        var list = new List<int> {
            1,

            2
        };
        var item = new Item {
            First = 1,

            Second = 2
        };
        Console.WriteLine(""{0}"",

            p);
        var functions = new List<Func<int>> {
            () => 1,

            () => 2
        };
        var actions = new List<Action> {
            () => {
                Console.WriteLine(1);

                Console.WriteLine(2);
            },

            () => Console.WriteLine(3)
        };
        return list.Count;
    }
}

class Item
{
    public int First;
    public int Second;
}", @"Imports System
Imports System.Collections.Generic
Imports System.Runtime.InteropServices

<Obsolete(""x"")>
<Serializable>
Friend Class TestClass
    <Obsolete>
    Public Function TestMethod(
        <[Optional]> p As Integer) As Integer
        Dim list = New List(Of Integer) From {
            1,
            2
        }
        Dim item = New Item With {
            .First = 1,
            .Second = 2
        }

        Console.WriteLine(""{0}"", p)
        Dim functions = New List(Of Func(Of Integer)) From {
            Function() 1,
            Function() 2
        }
        Dim actions = New List(Of Action) From {
            Sub()
                Console.WriteLine(1)

                Console.WriteLine(2)
            End Sub,
            Sub() Console.WriteLine(3)
        }
        Return list.Count
    End Function
End Class

Friend Class Item
    Public First As Integer
    Public Second As Integer
End Class", hasLineCommentConversionIssue: true); // The harness's comment pass turns the blank lines into comment lines, which stay within the statement
    }

    [Fact]
    public async Task BlankLinesBetweenStatementsAreKeptAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

class TestClass
{
    void TestMethod()
    {
        Console.WriteLine(1);

        Action action = () => {
            Console.WriteLine(2);

            Console.WriteLine(3);
        };
        // comment

        action();
    }

    void Other()
    {
    }
}", @"Imports System

Friend Class TestClass
    Private Sub TestMethod()
        Console.WriteLine(1)

        Dim action As Action = Sub()
                                   Console.WriteLine(2)

                                   Console.WriteLine(3)
                               End Sub
        ' comment

        action()
    End Sub

    Private Sub Other()
    End Sub
End Class");
    }

    [Fact]
    public async Task XmlDocAttributesAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    /// <summary>See <see cref=""System.Collections.Generic.Dictionary{TKey, TValue}""/> and <see href=""https://example.com"" langword=""x"" /></summary>
    /// <typeparam name=""T"">My type</typeparam>
    /// <param name=""variable"">My variable</param>
    /// <exception cref=""System.ArgumentException"">My exception occurs on <paramref name=""variable""/></exception>
    /// <seealso cref=""string.Substring(int, int)""/>
    public void TestMethod<T>(T variable)
    {
    }
}", @"Friend Class TestClass
    ''' <summary>See <see cref=""System.Collections.Generic.Dictionary(Of TKey, TValue)""/> and <see href=""https://example.com"" langword=""x""/></summary>
    ''' <typeparam name=""T"">My type</typeparam>
    ''' <param name=""variable"">My variable</param>
    ''' <exception cref=""System.ArgumentException"">My exception occurs on <paramref name=""variable""/></exception>
    ''' <seealso cref=""String.Substring(Integer, Integer)""/>
    Public Sub TestMethod(Of T)(variable As T)
    End Sub
End Class");
    }
}
