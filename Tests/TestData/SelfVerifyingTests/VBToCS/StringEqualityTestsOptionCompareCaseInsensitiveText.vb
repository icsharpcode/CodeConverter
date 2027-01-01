Option Compare Text 'Copy paste of StringEqualityTests.vb with this line and the first two tests added

Imports System
Imports System.Linq
Imports Xunit


Public Class StringEqualityTests

    <Fact> 'https://github.com/icsharpcode/CodeConverter/issues/1089
    Public Sub InvisibleCharactersEqualAnEmptyStringButNotNothing()
        Dim wordJoiner = ChrW(&H2060) & ""
        Assert.True(wordJoiner = "")
        Assert.False(wordJoiner = Nothing)
        Assert.False(wordJoiner = nullString)
        Assert.True(wordJoiner(0) = "")
        Select Case nullString
            Case wordJoiner
                Assert.True(False, "Nothing should not match")
        End Select
    End Sub

    <Fact>
    Public Sub SelectCaseOnACharIsCaseSensitive()
        Dim upper = "A"c
        Select Case "a"c
            Case upper ' A Char, so Option Compare Text doesn't apply
                Assert.True(False, "Should not match")
        End Select
    End Sub

    <Fact>
    Public Sub TestStringComparison()
        Dim s1 As String = Nothing
        Dim s2 As String = ""
        Assert.True(s1 = s2)
    End Sub

    <Fact>
    Public Sub VisualBasicSelectCaseComparesStringRanges()
        Dim record = ""
        For Each name In {"A", "Bob", "K", "Kb", "bob", "z", "", Nothing}
            Select Case name
                Case "A" To "K"
                    record &= "1"
                Case Is > "a", Is <= nullString
                    record &= "2"
                Case Else
                    record &= "0"
            End Select
        Next
        Assert.Equal("11121222", record)
    End Sub

    <Fact>
    Public Sub VisualBasicSelectCaseIsComparesOriginalString()
        Dim record = ""
        Dim letter = "A"c, text = "A"
        For Each name In {"A", "a", "b", "", ChrW(0).ToString(), nullString}
            Select Case name
                Case Is = letter : record &= "1"
                Case Else : record &= "0"
            End Select
            Select Case name
                Case Is <> letter : record &= "1"
                Case Else : record &= "0"
            End Select
            Select Case name
                Case Is = text : record &= "1"
                Case Else : record &= "0"
            End Select
            Select Case name
                Case Is <> text : record &= "1"
                Case Else : record &= "0"
            End Select
            Select Case name
                Case Is = Nothing : record &= "1"
                Case Else : record &= "0"
            End Select
            Select Case name
                Case Is = nullString : record &= "1"
                Case Else : record &= "0"
            End Select
            Select Case name
                Case Is <> "" : record &= "1 "
                Case Else : record &= "0 "
            End Select
        Next
        Assert.Equal("1010001 1010001 0101001 0101110 0101000 0101110 ", record)
    End Sub

    <Fact>
    Public Sub VisualBasicSelectCaseComparesOriginalString()
        Dim record = ""
        Dim letter = "b"c, nul = ChrW(0)
        For Each name In {"A", "a", "K", "b", "z", "", ChrW(0).ToString(), nullString}
            Select Case name
                Case Is = "A", Is > "M" : record &= "1"
                Case Else : record &= "0"
            End Select
            Select Case name
                Case Is <> "A", Is > "M" : record &= "1"
                Case Else : record &= "0"
            End Select
            Select Case name
                Case Is = "A", "Z" To "ZZ" : record &= "1"
                Case Else : record &= "0"
            End Select
            Select Case name
                Case Is < nul.ToString() : record &= "1"
                Case Is <= nul : record &= "2"
                Case Else : record &= "0"
            End Select
            Select Case name
                Case "K" : record &= "1"
                Case letter : record &= "2"
                Case nul : record &= "3"
                Case "" : record &= "4"
                Case Else : record &= "0"
            End Select
            Select Case name
                Case nul To letter : record &= "1 "
                Case Nothing : record &= "2 "
                Case Else : record &= "0 "
            End Select
        Next
        Assert.Equal("101001 101001 010010 010021 111000 010231 010231 010142 ", record)
    End Sub

    <Fact>
    Public Sub VisualBasicEqualityOfCharArrays()
        Assert.True(New Char() {} = New Char() {}, "Char arrays should be compared as strings because that's what happens in VB")
    End Sub

    <Fact>
    Public Sub VisualBasicEqualityOfCharAndString()
        Dim record = ""
        For Each c In "aA" & ChrW(0)
            For Each other In {"a", "ab", "", nullString}
                record &= If(c = other, "1", "0") & If(other = c, "1", "0") & If(c <> other, "1", "0") & If(other <> c, "1", "0")
                record &= If(If(other Is Nothing, c, "x"c) = other, "1 ", "0 ")
            Next
            record &= If(c = "a", "1", "0") & If("a" <> c, "1", "0") & If(c = "ab", "1", "0") & If(c = Nothing, "1", "0") & "/"
        Next
        Assert.Equal("11000 00110 00110 00110 1000/11000 00110 00110 00110 1000/00110 00110 11000 00110 0101/", record)
    End Sub

    Private nullObject As Object = Nothing
    Private nullString As String = Nothing
    Private emptyStringObject As Object = ""
    Private emptyString As String = ""
    Private nonEmptyString As String = "a"
    Private emptyCharArray As Char() = New Char() {}
    Private nullCharArray As Char() = Nothing

    <Fact> 'https://github.com/icsharpcode/CodeConverter/issues/105
    Public Sub VisualBasicEqualityOfEmptyStringAndNothingIsPreservedForNullObject()
        Dim record = ""
        If nullObject = nullObject Then record &= "1" Else record &= "0"
        If nullObject = nullString Then record &= "1" Else record &= "0"
        If nullObject = emptyStringObject Then record &= "1" Else record &= "0"
        If nullObject = emptyString Then record &= "1" Else record &= "0"
        If nullObject = nonEmptyString Then record &= "1" Else record &= "0"
        If nullObject = emptyCharArray Then record &= "1" Else record &= "0"
        If nullObject = nullCharArray Then record &= "1" Else record &= "0"
        Assert.Equal("1111011", record)
    End Sub

    <Fact> 'https://github.com/icsharpcode/CodeConverter/issues/105
    Public Sub VisualBasicEqualityOfEmptyStringAndNothingIsPreservedForNullString()
        Dim record = ""
        If nullString = nullObject Then record &= "1" Else record &= "0"
        If nullString = nullString Then record &= "1" Else record &= "0"
        If nullString = emptyStringObject Then record &= "1" Else record &= "0"
        If nullString = emptyString Then record &= "1" Else record &= "0"
        If nullString = nonEmptyString Then record &= "1" Else record &= "0"
        If nullString = emptyCharArray Then record &= "1" Else record &= "0"
        If nullString = nullCharArray Then record &= "1" Else record &= "0"
        Assert.Equal("1111011", record)
    End Sub

    <Fact> 'https://github.com/icsharpcode/CodeConverter/issues/105
    Public Sub VisualBasicEqualityOfEmptyStringAndNothingIsPreservedForEmptyStringObject()
        Dim record = ""
        If emptyStringObject = nullObject Then record &= "1" Else record &= "0"
        If emptyStringObject = nullString Then record &= "1" Else record &= "0"
        If emptyStringObject = emptyStringObject Then record &= "1" Else record &= "0"
        If emptyStringObject = emptyString Then record &= "1" Else record &= "0"
        If emptyStringObject = nonEmptyString Then record &= "1" Else record &= "0"
        If emptyStringObject = emptyCharArray Then record &= "1" Else record &= "0"
        If emptyStringObject = nullCharArray Then record &= "1" Else record &= "0"
        Assert.Equal("1111011", record)
    End Sub

    <Fact> 'https://github.com/icsharpcode/CodeConverter/issues/105
    Public Sub VisualBasicEqualityOfEmptyStringAndNothingIsPreservedForEmptyString()
        Dim record = ""
        If emptyString = nullObject Then record &= "1" Else record &= "0"
        If emptyString = nullString Then record &= "1" Else record &= "0"
        If emptyString = emptyStringObject Then record &= "1" Else record &= "0"
        If emptyString = emptyString Then record &= "1" Else record &= "0"
        If emptyString = nonEmptyString Then record &= "1" Else record &= "0"
        If emptyString = emptyCharArray Then record &= "1" Else record &= "0"
        If emptyString = nullCharArray Then record &= "1" Else record &= "0"
        Assert.Equal("1111011", record)
    End Sub

    <Fact> 'https://github.com/icsharpcode/CodeConverter/issues/105
    Public Sub VisualBasicEqualityOfEmptyStringAndNothingIsPreservedForNonEmptyString()
        Dim record = ""
        If nonEmptyString = nullObject Then record &= "1" Else record &= "0"
        If nonEmptyString = nullString Then record &= "1" Else record &= "0"
        If nonEmptyString = emptyStringObject Then record &= "1" Else record &= "0"
        If nonEmptyString = emptyString Then record &= "1" Else record &= "0"
        If nonEmptyString = nonEmptyString Then record &= "1" Else record &= "0"
        If nonEmptyString = emptyCharArray Then record &= "1" Else record &= "0"
        If nonEmptyString = nullCharArray Then record &= "1" Else record &= "0"
        Assert.Equal("0000100", record)
    End Sub

    <Fact> 'https://github.com/icsharpcode/CodeConverter/issues/105
    Public Sub VisualBasicEqualityOfEmptyStringAndNothingIsPreservedForEmptyCharArray()
        Dim record = ""
        If emptyCharArray = nullObject Then record &= "1" Else record &= "0"
        If emptyCharArray = nullString Then record &= "1" Else record &= "0"
        If emptyCharArray = emptyStringObject Then record &= "1" Else record &= "0"
        If emptyCharArray = emptyString Then record &= "1" Else record &= "0"
        If emptyCharArray = nonEmptyString Then record &= "1" Else record &= "0"
        If emptyCharArray = emptyCharArray Then record &= "1" Else record &= "0"
        If emptyCharArray = nullCharArray Then record &= "1" Else record &= "0"
        Assert.Equal("1111011", record)
    End Sub

    <Fact> 'https://github.com/icsharpcode/CodeConverter/issues/105
    Public Sub VisualBasicEqualityOfEmptyStringAndNothingIsPreservedForNullCharArray()
        Dim record = ""
        If nullCharArray = nullObject Then record &= "1" Else record &= "0"
        If nullCharArray = nullString Then record &= "1" Else record &= "0"
        If nullCharArray = emptyStringObject Then record &= "1" Else record &= "0"
        If nullCharArray = emptyString Then record &= "1" Else record &= "0"
        If nullCharArray = nonEmptyString Then record &= "1" Else record &= "0"
        If nullCharArray = emptyCharArray Then record &= "1" Else record &= "0"
        If nullCharArray = nullCharArray Then record &= "1" Else record &= "0"
        Assert.Equal("1111011", record)
    End Sub

    <Fact> 'https://github.com/icsharpcode/CodeConverter/issues/579
    Public Sub VisualBasicEqualityInSelectStatementPreservedForNullObject()
        Assert.Equal("1111011", GetVisualBasicEqualitySelectStatementMap(nullObject))
    End Sub

    <Fact> 'https://github.com/icsharpcode/CodeConverter/issues/579
    Public Sub VisualBasicEqualityInSelectStatementPreservedForNullString()
        Assert.Equal("1111011", GetVisualBasicEqualitySelectStatementMap(nullString))
    End Sub

    <Fact> 'https://github.com/icsharpcode/CodeConverter/issues/579
    Public Sub VisualBasicEqualityInSelectStatementPreservedForEmptyStringObject()
        Assert.Equal("1111011", GetVisualBasicEqualitySelectStatementMap(emptyStringObject))
    End Sub

    <Fact> 'https://github.com/icsharpcode/CodeConverter/issues/579
    Public Sub VisualBasicEqualityInSelectStatementPreservedForEmptyString()
        Assert.Equal("1111011", GetVisualBasicEqualitySelectStatementMap(emptyString))
    End Sub

    <Fact> 'https://github.com/icsharpcode/CodeConverter/issues/579
    Public Sub VisualBasicEqualityInSelectStatementPreservedForNonEmptyString()
        Assert.Equal("0000100", GetVisualBasicEqualitySelectStatementMap(nonEmptyString))
    End Sub

    <Fact> 'https://github.com/icsharpcode/CodeConverter/issues/579
    Public Sub VisualBasicEqualityInSelectStatementPreservedForEmptyCharArray()
        Assert.Equal("1111011", GetVisualBasicEqualitySelectStatementMap(emptyCharArray))
    End Sub

    <Fact> 'https://github.com/icsharpcode/CodeConverter/issues/579
    Public Sub VisualBasicEqualityInSelectStatementPreservedForNullCharArary()
        Assert.Equal("1111011", GetVisualBasicEqualitySelectStatementMap(nullCharArray))
    End Sub

    Public Overloads Function GetVisualBasicEqualitySelectStatementMap(toTest As String) As String
        Dim record = ""
        Select Case toTest
            Case nullObject
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case nullString
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case emptyStringObject
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case emptyString
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case nonEmptyString
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case emptyCharArray
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case nullCharArray
                record &= "1"
            Case Else
                record &= "0"
        End Select

        Return record
    End Function

    Public Overloads Function GetVisualBasicEqualitySelectStatementMap(toTest As Char()) As String
        Dim record = ""
        Select Case toTest
            Case nullObject
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case nullString
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case emptyStringObject
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case emptyString
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case nonEmptyString
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case emptyCharArray
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case nullCharArray
                record &= "1"
            Case Else
                record &= "0"
        End Select

        Return record
    End Function

    Public Overloads Function GetVisualBasicEqualitySelectStatementMap(toTest As Object) As String
        Dim record = ""
        Select Case toTest
            Case nullObject
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case nullString
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case emptyStringObject
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case emptyString
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case nonEmptyString
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case emptyCharArray
                record &= "1"
            Case Else
                record &= "0"
        End Select
        Select Case toTest
            Case nullCharArray
                record &= "1"
            Case Else
                record &= "0"
        End Select

        Return record
    End Function
End Class
